using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;

namespace LithiumGameplay;

public enum StaffCheck
{
    Staff,
    Player,
    NoAnswer
}

public sealed record StaffCheckResult(StaffCheck Check, StaffIdentity? Identity, TimeSpan Latency);

public enum StaffOutcome
{
    Done,
    Refused,
    Forbidden,
    SignedOut,
    Unknown
}

public sealed record StaffReply<T>(StaffOutcome Outcome, string Message, T? Value, TimeSpan Latency)
    where T : class
{
    public bool IsDone => Outcome == StaffOutcome.Done;
}

// Talks to the configured server only, over HTTPS, and never follows a redirect with the login of the player.
public sealed class LithiumStaffClient
{
    public const int MaxBytes = 256 * 1024;
    public const int MaxBanMinutes = 7 * 24 * 60;
    public const int ItemsPerPage = 20;

    private const int MaxReason = 200;
    private const int MaxTokens = 1_000_000;

    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull
    };

    private readonly HttpClient _http;
    private readonly Uri _server;
    private readonly TimeSpan _checkTimeout;
    private readonly TimeSpan _actionTimeout;

    public LithiumStaffClient(HttpClient http, Uri server, TimeSpan? checkTimeout = null, TimeSpan? actionTimeout = null)
    {
        if (!server.IsAbsoluteUri || server.Scheme != Uri.UriSchemeHttps)
        {
            throw new ArgumentException("Staff tools need an HTTPS address.", nameof(server));
        }

        (_http, _server) = (http, new Uri(server.GetLeftPart(UriPartial.Authority) + "/lithium/"));
        _checkTimeout = checkTimeout ?? TimeSpan.FromSeconds(5);
        _actionTimeout = actionTimeout ?? TimeSpan.FromSeconds(10);
    }

    public async Task<StaffCheckResult> CheckAsync(SessionToken token, int accountId, CancellationToken cancellationToken = default)
    {
        var answer = await SendAsync(HttpMethod.Get, "staff/me", null, token, _checkTimeout, cancellationToken).ConfigureAwait(false);
        if (answer.Status is null or HttpStatusCode.Unauthorized or HttpStatusCode.TooManyRequests or >= HttpStatusCode.InternalServerError)
        {
            return new StaffCheckResult(StaffCheck.NoAnswer, null, answer.Latency);
        }

        var identity = answer.Status == HttpStatusCode.OK && answer.Body is { } body ? StaffReplies.ReadIdentity(body, accountId) : null;
        return identity is null or { Role: StaffRole.Player }
            ? new StaffCheckResult(StaffCheck.Player, null, answer.Latency)
            : new StaffCheckResult(StaffCheck.Staff, identity, answer.Latency);
    }

    public Task<StaffReply<StaffServerStatus>> GetModStatusAsync(SessionToken token, CancellationToken cancellationToken = default) =>
        GetAsync("mod/status", StaffReplies.ReadStatus, token, cancellationToken);

    public Task<StaffReply<IReadOnlyList<StaffTarget>>> SearchPlayersAsync(SessionToken token, string query, CancellationToken cancellationToken = default) =>
        GetAsync($"mod/players/search?q={Uri.EscapeDataString(query)}", StaffReplies.ReadPlayers, token, cancellationToken);

    public Task<StaffReply<object>> WarnAsync(SessionToken token, string username, string reason, CancellationToken cancellationToken = default) =>
        PostAsync("mod/players/warn", new { TargetUsername = username, Reason = Cut(reason) }, $"@{username} was warned.", token, cancellationToken);

    public Task<StaffReply<object>> TempBanAsync(SessionToken token, string username, int minutes, string reason, CancellationToken cancellationToken = default) =>
        minutes is < 1 or > MaxBanMinutes
            ? Refuse("A temporary ban lasts between 1 minute and 7 days.")
            : PostAsync("mod/players/temp-ban", new { TargetUsername = username, DurationMinutes = minutes, Reason = Cut(reason) }, $"@{username} is banned for {BanLength.Describe(minutes)}.", token, cancellationToken);

    public Task<StaffReply<object>> UnlistRoomAsync(SessionToken token, long roomId, string reason, CancellationToken cancellationToken = default) =>
        PostAsync("mod/rooms/unlist", new { RoomId = roomId, Reason = Cut(reason) }, "The room is unlisted now.", token, cancellationToken, "The server protects this room. Official rooms cannot be unlisted.");

    public Task<StaffReply<object>> ClearScoreAsync(SessionToken token, string username, long roomId, string reason, int? statChannel = null, CancellationToken cancellationToken = default) =>
        PostAsync("mod/leaderboards/clear", new { TargetUsername = username, RoomId = roomId, StatChannel = statChannel, Reason = Cut(reason) }, $"The scores of @{username} in this room are cleared.", token, cancellationToken);

    public Task<StaffReply<StaffServerStatus>> GetAdminStatusAsync(SessionToken token, CancellationToken cancellationToken = default) =>
        GetAsync("admin/status", StaffReplies.ReadStatus, token, cancellationToken);

    public Task<StaffReply<object>> GrantTokensAsync(SessionToken token, int amount, string? username = null, CancellationToken cancellationToken = default) =>
        amount is < 1 or > MaxTokens
            ? Refuse("That is not a valid number of tokens.")
            : PostAsync("admin/tokens/grant", new { Amount = amount, TargetUsername = username }, string.Create(CultureInfo.InvariantCulture, $"{amount:N0} tokens were added."), token, cancellationToken);

    public Task<StaffReply<IReadOnlyList<StaffItem>>> GetItemsAsync(SessionToken token, string query, int offset, CancellationToken cancellationToken = default) =>
        GetAsync(string.Create(CultureInfo.InvariantCulture, $"admin/items/quick-list?q={Uri.EscapeDataString(query)}&limit={ItemsPerPage}&offset={Math.Max(0, offset)}"), StaffReplies.ReadItems, token, cancellationToken);

    public Task<StaffReply<object>> GrantItemAsync(SessionToken token, StaffItem item, string? username = null, CancellationToken cancellationToken = default) =>
        PostAsync("admin/items/grant", new { ItemId = item.ToJsonId(), TargetUsername = username }, $"{item.Name} was added.", token, cancellationToken);

    public Task<StaffReply<object>> ResetDailyCapAsync(SessionToken token, string? username = null, CancellationToken cancellationToken = default) =>
        PostAsync("admin/rewards/reset-daily-cap", new { TargetUsername = username }, "The daily box cap is reset.", token, cancellationToken);

    public Task<StaffReply<object>> SetSpotlightAsync(SessionToken token, SpotlightChoice choice, CancellationToken cancellationToken = default) =>
        PostAsync("admin/spotlight/set", new { Activity = choice.Key }, $"The spotlight is on {choice.Title}.", token, cancellationToken);

    public Task<StaffReply<object>> ClearOwnScoresAsync(SessionToken token, long? roomId, int? statChannel = null, CancellationToken cancellationToken = default) =>
        PostAsync("admin/leaderboards/clear-self", new { RoomId = roomId, StatChannel = statChannel }, "Your scores are cleared.", token, cancellationToken);

    public Task<StaffReply<object>> BanAsync(SessionToken token, string username, string reason, CancellationToken cancellationToken = default) =>
        PostAsync("admin/players/ban", new { TargetUsername = username, Reason = Cut(reason) }, $"@{username} is banned.", token, cancellationToken);

    public Task<StaffReply<object>> UnbanAsync(SessionToken token, string username, CancellationToken cancellationToken = default) =>
        PostAsync("admin/players/unban", new { TargetUsername = username }, $"@{username} is no longer banned.", token, cancellationToken);

    public Task<StaffReply<object>> PauseSignUpsAsync(SessionToken token, bool isPaused, CancellationToken cancellationToken = default) =>
        PostAsync("admin/signups/toggle", new { Paused = isPaused }, isPaused ? "Nobody can sign up now." : "Players can sign up again.", token, cancellationToken);

    private static Task<StaffReply<object>> Refuse(string message) => Task.FromResult(new StaffReply<object>(StaffOutcome.Refused, message, null, TimeSpan.Zero));

    private static string Cut(string reason) => GameText.Clean(reason, MaxReason) ?? "";

    private async Task<StaffReply<T>> GetAsync<T>(string path, Func<JsonElement, T?> read, SessionToken token, CancellationToken cancellationToken)
        where T : class
    {
        var answer = await SendAsync(HttpMethod.Get, path, null, token, _actionTimeout, cancellationToken).ConfigureAwait(false);
        if (!answer.IsSuccess)
        {
            return Explain<T>(answer, "The server did not answer. Try again.", null);
        }

        return answer.Body is { } body && read(body) is { } value
            ? new StaffReply<T>(StaffOutcome.Done, "", value, answer.Latency)
            : new StaffReply<T>(StaffOutcome.Unknown, "The server sent an answer this add-on does not understand.", null, answer.Latency);
    }

    private async Task<StaffReply<object>> PostAsync(string path, object body, string done, SessionToken token, CancellationToken cancellationToken, string? forbidden = null)
    {
        var answer = await SendAsync(HttpMethod.Post, path, JsonSerializer.SerializeToUtf8Bytes(body, Options), token, _actionTimeout, cancellationToken).ConfigureAwait(false);
        return answer.IsSuccess
            ? new StaffReply<object>(StaffOutcome.Done, StaffReplies.ReadMessage(answer.Body) ?? done, null, answer.Latency)
            : Explain<object>(answer, "No answer, so it may or may not have worked. Check before you try again.", forbidden);
    }

    private static StaffReply<T> Explain<T>(Answer answer, string silence, string? forbidden)
        where T : class
    {
        var message = JsonFields.ReadText(answer.Body, "error", 40) == "not_found" && StaffReplies.ReadMessage(answer.Body)?.StartsWith("No route", StringComparison.Ordinal) == true
            ? null
            : StaffReplies.ReadMessage(answer.Body);
        return answer.Status switch
        {
            null => new StaffReply<T>(StaffOutcome.Unknown, silence, null, answer.Latency),
            HttpStatusCode.Unauthorized => new StaffReply<T>(StaffOutcome.SignedOut, "Your login is not valid any more.", null, answer.Latency),
            HttpStatusCode.Forbidden => new StaffReply<T>(StaffOutcome.Forbidden, message ?? forbidden ?? "The server did not allow this.", null, answer.Latency),
            HttpStatusCode.NotFound => new StaffReply<T>(StaffOutcome.Refused, message ?? "This server does not have this tool.", null, answer.Latency),
            HttpStatusCode.Conflict => new StaffReply<T>(StaffOutcome.Refused, message ?? forbidden ?? "The server refused this.", null, answer.Latency),
            HttpStatusCode.TooManyRequests => new StaffReply<T>(StaffOutcome.Refused, message ?? "Too many requests. Wait a minute.", null, answer.Latency),
            >= HttpStatusCode.InternalServerError => new StaffReply<T>(StaffOutcome.Unknown, $"The server has a problem (HTTP {(int)answer.Status}). Check before you try again.", null, answer.Latency),
            _ => new StaffReply<T>(StaffOutcome.Refused, message ?? $"The server refused this (HTTP {(int)answer.Status}).", null, answer.Latency)
        };
    }

    private async Task<Answer> SendAsync(HttpMethod method, string path, byte[]? body, SessionToken token, TimeSpan timeout, CancellationToken cancellationToken)
    {
        var clock = Stopwatch.StartNew();
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(timeout);
        try
        {
            using var request = new HttpRequestMessage(method, new Uri(_server, path));
            request.Headers.Authorization = token.ToHeader();
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            if (body is not null)
            {
                request.Content = new ByteArrayContent(body) { Headers = { ContentType = new MediaTypeHeaderValue("application/json") } };
            }

            using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, deadline.Token).ConfigureAwait(false);
            var content = await ServerHttp.ReadAsync(response, MaxBytes, deadline.Token).ConfigureAwait(false);
            return new Answer(response.StatusCode, Parse(content, token), clock.Elapsed);
        }
        catch (Exception exception) when (exception is OperationCanceledException or HttpRequestException or IOException)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return new Answer(null, null, clock.Elapsed);
        }
    }

    private static JsonElement? Parse(ReadOnlyMemory<byte> content, SessionToken token)
    {
        try
        {
            using var document = JsonDocument.Parse(content, JsonFields.Options);
            return token.IsPartOf(document.RootElement.GetRawText()) ? null : document.RootElement.Clone();
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private sealed record Answer(HttpStatusCode? Status, JsonElement? Body, TimeSpan Latency)
    {
        public bool IsSuccess => Status is { } status && (int)status is >= 200 and < 300;
    }
}
