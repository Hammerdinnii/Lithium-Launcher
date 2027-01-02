using System.Buffers;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json;
using LithiumLauncher.Core.Configuration;

namespace LithiumLauncher.Core.Accounts;

public sealed class AccountClient(HttpClient httpClient, TimeSpan? timeout = null)
{
    public const string RegisterPath = "launcher/register";
    public const string ClientHeader = "X-Lithium-Client";
    public const string ClientName = "launcher";

    private const int MaxMessageLength = 300;
    private const int MaxCodes = 32;
    private const int MaxCodeLength = 64;

    private const string UnclearMessage =
        "It is not clear whether your account was made. Sign in on the website first. If that works, make new recovery codes there.";

    private static readonly TimeSpan LongestWait = TimeSpan.FromDays(1);

    private readonly TimeSpan _timeout = timeout ?? TimeSpan.FromSeconds(30);

    public async Task<AccountResult> CreateAsync(string? serverUrl, string username, string password, CancellationToken cancellationToken = default)
    {
        username = username.Trim();
        if (AccountRules.FindUsernameProblem(username) is { } badName)
        {
            return new AccountResult(AccountOutcome.Refused, badName);
        }

        if (AccountRules.FindPasswordProblem(password, username) is { } badPassword)
        {
            return new AccountResult(AccountOutcome.Refused, badPassword);
        }

        if (ServerUrlPolicy.Evaluate(serverUrl).Address is not { } server)
        {
            return new AccountResult(AccountOutcome.Unreachable, "No server is set. Open Settings and check the server address.");
        }

        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(_timeout);
        var body = WriteBody(username, password);
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(server, RegisterPath)) { Content = new ByteArrayContent(body) };
            request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
            request.Headers.Add(ClientHeader, ClientName);
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            using var response = await httpClient
                .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, deadline.Token)
                .ConfigureAwait(false);
            return await ReadAsync(response, username, deadline.Token).ConfigureAwait(false);
        }
        catch (HttpRequestException exception) when (NothingWasSent(exception))
        {
            return new AccountResult(AccountOutcome.Unreachable, "The server could not be reached, so no account was made. Check your internet connection and try again.");
        }
        catch (Exception exception) when (exception is OperationCanceledException or HttpRequestException or IOException)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return new AccountResult(AccountOutcome.Unclear, $"The server did not answer. {UnclearMessage}");
        }
        finally
        {
            CryptographicOperations.ZeroMemory(body);
        }
    }

    private static async Task<AccountResult> ReadAsync(HttpResponseMessage response, string username, CancellationToken cancellationToken)
    {
        switch (response.StatusCode)
        {
            case HttpStatusCode.OK or HttpStatusCode.Created:
                return ReadAccount(await response.ReadLimitedAsync(cancellationToken).ConfigureAwait(false), username);
            case HttpStatusCode.NotFound or HttpStatusCode.MethodNotAllowed or HttpStatusCode.NotImplemented:
            case >= HttpStatusCode.MultipleChoices and < HttpStatusCode.BadRequest:
                return new AccountResult(AccountOutcome.NotSupported, "This server does not take sign-ups from the launcher yet. You can make your account on its website instead.");
        }

        var (message, field, wait) = await ReadRefusalAsync(response, cancellationToken).ConfigureAwait(false);
        return response.StatusCode switch
        {
            HttpStatusCode.Conflict => new AccountResult(AccountOutcome.BadUsername, message ?? "That username is already taken. Try another one."),
            HttpStatusCode.TooManyRequests => new AccountResult(AccountOutcome.TooManyTries, message ?? "Too many sign-ups from your network. Wait a moment, then try again.")
            {
                RetryAfter = ReadWait(response.Headers.RetryAfter) ?? wait
            },
            HttpStatusCode.ServiceUnavailable => new AccountResult(AccountOutcome.Refused, message ?? "The server cannot make new accounts right now. Try again later.")
            {
                RetryAfter = ReadWait(response.Headers.RetryAfter) ?? wait
            },
            >= HttpStatusCode.InternalServerError => new AccountResult(AccountOutcome.Unclear, $"The server had a problem. {UnclearMessage}"),
            _ => new AccountResult(
                message is null ? AccountOutcome.Refused : field switch
                {
                    "username" => AccountOutcome.BadUsername,
                    "password" => AccountOutcome.BadPassword,
                    _ => AccountOutcome.Refused
                },
                message ?? "The server did not accept this sign-up. Check your username and password.")
        };
    }

    private static AccountResult ReadAccount(ReadOnlyMemory<byte> json, string username)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            if (root.ValueKind == JsonValueKind.Object
                && root.TryGetProperty("recoveryCodes", out var list)
                && list.ValueKind == JsonValueKind.Array
                && list.GetArrayLength() is > 0 and <= MaxCodes)
            {
                var codes = list.EnumerateArray().Select(PlainText.Read).ToArray();
                if (codes.All(IsCode))
                {
                    var name = root.TryGetProperty("username", out var value) ? PlainText.Read(value) : null;
                    return new AccountResult(AccountOutcome.Created, "Your account is ready.")
                    {
                        Account = new NewAccount(name is not null && AccountRules.FindUsernameProblem(name) is null ? name.Trim() : username, codes!)
                    };
                }
            }
        }
        catch (JsonException)
        {
        }

        return new AccountResult(
            AccountOutcome.Unclear,
            "Your account was made, but the launcher could not read the recovery codes. Sign in on the website and make new ones there.");
    }

    private static async Task<(string? Message, string? Field, TimeSpan? Wait)> ReadRefusalAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        try
        {
            using var document = JsonDocument.Parse(await response.ReadLimitedAsync(cancellationToken).ConfigureAwait(false));
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return default;
            }

            var message = new[] { "message", "error_description", "error" }
                .Select(name => root.TryGetProperty(name, out var value) ? PlainText.Clean(PlainText.Read(value), MaxMessageLength) : null)
                .FirstOrDefault(text => text?.Contains(' ') == true);
            TimeSpan? wait = root.TryGetProperty("retryAfterSeconds", out var number) && number.ValueKind == JsonValueKind.Number && number.TryGetInt32(out var seconds)
                ? Limit(TimeSpan.FromSeconds(seconds))
                : null;
            return (message, root.TryGetProperty("field", out var field) ? PlainText.Read(field) : null, wait);
        }
        catch (Exception exception) when (exception is JsonException or IOException or HttpRequestException)
        {
            return default;
        }
    }

    private static byte[] WriteBody(string username, string password)
    {
        var buffer = new ArrayBufferWriter<byte>(1024);
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            writer.WriteString("username", username);
            writer.WriteString("password", password);
            writer.WriteEndObject();
        }

        var body = buffer.WrittenSpan.ToArray();
        buffer.Clear();
        return body;
    }

    private static TimeSpan? ReadWait(RetryConditionHeaderValue? header)
    {
        return Limit(header?.Delta ?? header?.Date - DateTimeOffset.UtcNow);
    }

    private static TimeSpan? Limit(TimeSpan? wait) => wait > TimeSpan.Zero ? (wait < LongestWait ? wait : LongestWait) : null;

    private static bool IsCode(string? code) =>
        code is { Length: >= 8 and <= MaxCodeLength } && code.All(character => char.IsAsciiLetterOrDigit(character) || character == '-');

    private static bool NothingWasSent(HttpRequestException exception) => exception.HttpRequestError
        is HttpRequestError.NameResolutionError
        or HttpRequestError.ConnectionError
        or HttpRequestError.SecureConnectionError
        or HttpRequestError.ProxyTunnelError;
}
