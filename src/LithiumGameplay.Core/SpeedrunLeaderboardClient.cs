using System.Globalization;
using System.Net;
using System.Text.Json;
using static LithiumGameplay.JsonFields;

namespace LithiumGameplay;

public sealed record SpeedrunTrack(string PlaceId, string Key, string Title)
{
    public static IReadOnlyList<SpeedrunTrack> All { get; } = new SpeedrunTrack[]
    {
        new("GoldenTrophy", "GoldenTrophy", "Golden Trophy"),
        new("CrimsonCauldron", "CrimsonCauldron", "Crimson Cauldron"),
        new("Jumbotron", "Jumbotron", "Rise of Jumbotron"),
        new("LostSkulls", "IsleOfLostSkulls", "Isle of Lost Skulls"),
        new("Crescendo", "Crescendo", "Crescendo"),
        new("StuntRunner", "StuntRunner", "Stunt Runner")
    };

    public static SpeedrunTrack? Of(GamePlace place) => All.FirstOrDefault(track => track.PlaceId == place.Id);
}

public sealed record SpeedrunSubmission(string ActivityKey, string Category, long TimeMs, string AchievedRank, DateTimeOffset StartedAt, DateTimeOffset FinishedAt, string ClientVersion)
{
    public static SpeedrunSubmission? Create(RunResult result) => result.Proof is { } proof && SpeedrunTrack.Of(result.Activity) is { } track
        ? new SpeedrunSubmission(track.Key, proof.Category, (long)result.Time.TotalMilliseconds, "", proof.StartedAt, proof.FinishedAt, ServerHttp.ClientVersion)
        : null;
}

public enum SpeedrunOutcome
{
    Done,
    Held,
    Refused,
    SignedOut,
    Unavailable,
    NoAnswer
}

public sealed record SubmitReply(SpeedrunOutcome Outcome, int? Rank = null);

public sealed record SpeedrunRank(string ActivityKey, string Category, TimeSpan Time, int? Rank, int? Entries);

public sealed record PlayerRanks(IReadOnlyList<SpeedrunRank> Bests, int Waiting)
{
    public SpeedrunRank? Find(SpeedrunTrack track, string category) => Bests.FirstOrDefault(best => best.ActivityKey == track.Key && best.Category == category);
}

public sealed record RanksReply(SpeedrunOutcome Outcome, PlayerRanks? Ranks = null);

public sealed class SpeedrunLeaderboardClient
{
    public static readonly TimeSpan StandardTimeout = TimeSpan.FromSeconds(10);

    private const string DateFormat = "yyyy-MM-dd'T'HH:mm:ss.fff'Z'";

    private readonly SignedRequests _requests;
    private readonly TimeSpan _timeout;

    public SpeedrunLeaderboardClient(HttpClient http, Uri server, TimeSpan? timeout = null) =>
        (_requests, _timeout) = (new SignedRequests(http, server), timeout ?? StandardTimeout);

    public async Task<SubmitReply> SubmitAsync(SessionToken token, SpeedrunSubmission run, CancellationToken cancellationToken = default)
    {
        var answer = await _requests.SendAsync(HttpMethod.Post, "speedruns/submit", Write(run), token, _timeout, cancellationToken).ConfigureAwait(false);
        return answer.IsSuccess ? ReadSubmit(answer.Body, run) : new SubmitReply(Explain(answer));
    }

    public async Task<RanksReply> GetRanksAsync(SessionToken token, int accountId, CancellationToken cancellationToken = default)
    {
        var answer = await _requests.SendAsync(HttpMethod.Get, "speedruns/me", null, token, _timeout, cancellationToken).ConfigureAwait(false);
        if (!answer.IsSuccess)
        {
            return new RanksReply(Explain(answer));
        }

        return ReadRanks(answer.Body, accountId) is { } ranks ? new RanksReply(SpeedrunOutcome.Done, ranks) : new RanksReply(SpeedrunOutcome.Unavailable);
    }

    private static SpeedrunOutcome Explain(SignedAnswer answer) => answer.Status switch
    {
        null or HttpStatusCode.RequestTimeout or HttpStatusCode.TooManyRequests or >= HttpStatusCode.InternalServerError => SpeedrunOutcome.NoAnswer,
        HttpStatusCode.Unauthorized => SpeedrunOutcome.SignedOut,
        HttpStatusCode.BadRequest or HttpStatusCode.Forbidden => SpeedrunOutcome.Refused,
        _ => SpeedrunOutcome.Unavailable
    };

    private static byte[] Write(SpeedrunSubmission run) => JsonSerializer.SerializeToUtf8Bytes(new Dictionary<string, object>
    {
        ["activityKey"] = run.ActivityKey,
        ["category"] = run.Category,
        ["timeMs"] = run.TimeMs,
        ["achievedRank"] = run.AchievedRank,
        ["startedAt"] = Moment(run.StartedAt),
        ["finishedAt"] = Moment(run.FinishedAt),
        ["clientVersion"] = run.ClientVersion
    });

    private static string Moment(DateTimeOffset time) => time.UtcDateTime.ToString(DateFormat, CultureInfo.InvariantCulture);

    private static SubmitReply ReadSubmit(JsonElement? body, SpeedrunSubmission run)
    {
        SpeedrunOutcome? outcome = ReadText(body, "status", 20) switch
        {
            "verified" => SpeedrunOutcome.Done,
            "quarantined" => SpeedrunOutcome.Held,
            _ => null
        };
        var isThisRun = ReadFlag(body, "ok")
            && ReadText(body, "activityKey", 64) == run.ActivityKey
            && ReadText(body, "category", 20) == run.Category
            && ReadWhole(body, "timeMs") == run.TimeMs;
        return outcome is { } known && isThisRun
            ? new SubmitReply(known, known == SpeedrunOutcome.Done ? ReadWhole(body, "rank") : null)
            : new SubmitReply(SpeedrunOutcome.Unavailable);
    }

    private static PlayerRanks? ReadRanks(JsonElement? body, int accountId) =>
        ReadWhole(body, "accountId") == accountId && Get(body, "bests") is { ValueKind: JsonValueKind.Array } bests
            ? new PlayerRanks(ReadList(bests, ReadRank), Get(body, "pending") is { ValueKind: JsonValueKind.Array } waiting ? waiting.GetArrayLength() : 0)
            : null;

    private static SpeedrunRank? ReadRank(JsonElement item) =>
        ReadText(item, "activityKey", 64) is { } key && ReadText(item, "category", 20) is { } category && SquadCategory.All.Contains(category) && ReadWhole(item, "timeMs") is { } time
            ? new SpeedrunRank(key, category, TimeSpan.FromMilliseconds(time), ReadWhole(item, "rank"), ReadWhole(item, "entries"))
            : null;

    private static int? ReadWhole(JsonElement? element, string name) => ReadNumber(element, name) is >= 1 and <= int.MaxValue and { } number && number == Math.Floor(number) ? (int)number : null;
}
