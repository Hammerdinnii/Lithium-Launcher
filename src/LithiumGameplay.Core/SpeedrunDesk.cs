using System.Collections.Concurrent;
using System.Globalization;

namespace LithiumGameplay;

public sealed class SpeedrunDesk
{
    public static readonly TimeSpan UndoWindow = TimeSpan.FromSeconds(8);
    public static readonly TimeSpan FirstRetry = TimeSpan.FromSeconds(30);
    public static readonly TimeSpan LongestWait = TimeSpan.FromMinutes(8);

    public const int MaxWaiting = 5;

    private const string Checking = "pending rank verification";

    private readonly SpeedrunLeaderboardClient _client;
    private readonly IGameLogin _login;
    private readonly Func<TimeSpan> _clock;
    private readonly ConcurrentQueue<Action> _arrived = new();
    private readonly List<Waiting> _waiting = new();
    private CancellationTokenSource _session = new();
    private Waiting? _latest;
    private int _account = -1;
    private bool _isSending;

    public SpeedrunDesk(SpeedrunLeaderboardClient client, IGameLogin login, Func<TimeSpan> clock) => (_client, _login, _clock) = (client, login, clock);

    public string Line { get; private set; } = "";

    public PlayerRanks? Ranks { get; private set; }

    public string Message { get; private set; } = "";

    public string Category { get; private set; } = SquadCategory.Solo;

    public bool IsExpanded { get; private set; }

    public bool IsLoading { get; private set; }

    public bool IsBusy => _isSending || IsLoading;

    public int Unsent => _waiting.Count;

    public int Version { get; private set; }

    public void Tick()
    {
        FollowLogin();
        while (_arrived.TryDequeue(out var action))
        {
            action();
        }

        var now = _clock();
        if (_isSending || _waiting.Find(run => run.DueAt <= now) is not { } next)
        {
            return;
        }

        if (_login.ReadToken() is { } token)
        {
            _isSending = true;
            next.IsSent = true;
            Run(cancel => _client.SubmitAsync(token, next.Run, cancel), reply => Settle(next, reply), () => Settle(next, new SubmitReply(SpeedrunOutcome.Unavailable)));
        }
        else
        {
            TryLater(next);
        }
    }

    public void Finish(RunResult result)
    {
        _latest = null;
        FollowLogin();
        if (SpeedrunSubmission.Create(result) is not { } run)
        {
            Line = Note(result.IsSaved, result.IsHandTimed ? "only full auto timer runs are ranked" : "the players here could not be counted");
            return;
        }

        if (_account <= 0)
        {
            Line = Note(result.IsSaved, "sign in to get a rank");
            return;
        }

        if (_waiting.Count == MaxWaiting)
        {
            _waiting.RemoveAt(0);
        }

        var now = _clock();
        _latest = new Waiting(run, result.IsSaved, now + LongestWait) { DueAt = now + UndoWindow };
        _waiting.Add(_latest);
        Line = Note(result.IsSaved, "your rank follows in a moment");
    }

    public void TakeBack()
    {
        Line = _latest is { IsSent: true } ? "Taken back here. The sent time stays online." : "";
        if (_latest is { IsSent: false } run)
        {
            _waiting.Remove(run);
        }

        _latest = null;
    }

    public void HideLine() => (Line, _latest) = ("", null);

    public void Toggle()
    {
        IsExpanded = !IsExpanded;
        Changed();
        if (IsExpanded)
        {
            Refresh();
        }
    }

    public void Choose(string category)
    {
        Category = category;
        Changed();
    }

    public void Refresh()
    {
        FollowLogin();
        if (IsLoading)
        {
            return;
        }

        if (_account <= 0 || _login.ReadToken() is not { } token)
        {
            Say("Sign in first.");
            return;
        }

        var account = _account;
        IsLoading = true;
        Say("Loading...");
        Run(cancel => _client.GetRanksAsync(token, account, cancel), Show, () => Show(new RanksReply(SpeedrunOutcome.Unavailable)));
    }

    private static string Note(bool isSaved, string text) => isSaved ? $"Saved locally - {text}" : char.ToUpperInvariant(text[0]) + text[1..];

    private static string Describe(Waiting run, int? rank)
    {
        var squad = SquadCategory.TitleOf(run.Run.Category);
        return (run.IsSaved, rank) switch
        {
            (true, { } place) => string.Create(CultureInfo.InvariantCulture, $"PB Saved! Global #{place} ({squad})"),
            (true, null) => $"PB Saved! ({squad})",
            (false, { } place) => string.Create(CultureInfo.InvariantCulture, $"Time Submitted - Rank #{place} ({squad})"),
            _ => $"Time Submitted ({squad})"
        };
    }

    private void Settle(Waiting run, SubmitReply reply)
    {
        _isSending = false;
        if (reply.Outcome is SpeedrunOutcome.NoAnswer or SpeedrunOutcome.SignedOut)
        {
            TryLater(run);
            return;
        }

        _waiting.Remove(run);
        Tell(run, reply.Outcome switch
        {
            SpeedrunOutcome.Done => Describe(run, reply.Rank),
            SpeedrunOutcome.Held => Note(run.IsSaved, Checking),
            SpeedrunOutcome.Refused => Note(run.IsSaved, "this time is not ranked"),
            _ => Note(run.IsSaved, "this server has no ranks yet")
        });
        if (IsExpanded && reply.Outcome is SpeedrunOutcome.Done or SpeedrunOutcome.Held)
        {
            Refresh();
        }
    }

    private void TryLater(Waiting run)
    {
        run.DueAt = _clock() + run.Retry;
        run.Retry *= 2;
        if (run.DueAt <= run.GivesUpAt)
        {
            Tell(run, Note(run.IsSaved, Checking));
            return;
        }

        _waiting.Remove(run);
        Tell(run, Note(run.IsSaved, "the server did not answer"));
    }

    private void Tell(Waiting run, string line)
    {
        if (ReferenceEquals(run, _latest))
        {
            Line = line;
        }
    }

    private void Show(RanksReply reply)
    {
        IsLoading = false;
        Ranks = reply.Ranks ?? Ranks;
        Say(reply.Outcome switch
        {
            SpeedrunOutcome.Done => "",
            SpeedrunOutcome.SignedOut => "Your login is not valid any more.",
            SpeedrunOutcome.NoAnswer => "The server did not answer. Try again.",
            SpeedrunOutcome.Refused => "The server did not allow this.",
            _ => "This server has no speedrun ranks yet."
        });
    }

    private void FollowLogin()
    {
        var account = _login.AccountId;
        if (account == _account || account <= 0 && _account <= 0)
        {
            return;
        }

        _session.Cancel();
        _session = new CancellationTokenSource();
        _waiting.Clear();
        (_account, _isSending, IsLoading, Ranks, Message) = (account, false, false, null, "");
        if (_latest is not null)
        {
            HideLine();
        }

        Changed();
    }

    private void Run<T>(Func<CancellationToken, Task<T>> work, Action<T> arrived, Action failed)
    {
        var session = _session;
        _ = Task.Run(async () =>
        {
            Action next;
            try
            {
                var result = await work(session.Token).ConfigureAwait(false);
                next = () => arrived(result);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception)
            {
                next = failed;
            }

            _arrived.Enqueue(() =>
            {
                if (ReferenceEquals(session, _session))
                {
                    next();
                }
            });
        });
    }

    private void Say(string message)
    {
        Message = message;
        Changed();
    }

    private void Changed() => Version++;

    private sealed record Waiting(SpeedrunSubmission Run, bool IsSaved, TimeSpan GivesUpAt)
    {
        public TimeSpan DueAt { get; set; }

        public TimeSpan Retry { get; set; } = FirstRetry;

        public bool IsSent { get; set; }
    }
}
