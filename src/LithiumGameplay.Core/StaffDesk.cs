using System.Collections.Concurrent;
using System.Globalization;
using static LithiumGameplay.LithiumFeatureRegistry;

namespace LithiumGameplay;

public interface IGameLogin
{
    int AccountId { get; }

    SessionToken? ReadToken();
}

// What the staff tools need to know about the running game. Everything is read on the game's main thread.
public interface IStaffWorld : IGameLogin
{
    string Scene { get; }

    CurrentRoom? Room { get; }

    IReadOnlyList<StaffTarget> FindPlayersHere();
}

public enum StaffArea
{
    ModServer,
    ModPlayer,
    ModRoom,
    AdminServer,
    AdminEconomy,
    AdminRewards,
    AdminScores,
    AdminBan,
    AdminSignUps
}

// The logic behind the staff panels. It lives on the main thread; only the requests run elsewhere.
public sealed class StaffDesk
{
    public static readonly TimeSpan TokenInterval = TimeSpan.FromSeconds(1);
    public static readonly TimeSpan CheckInterval = TimeSpan.FromMinutes(5);
    public static readonly TimeSpan DiagnosticsInterval = TimeSpan.FromSeconds(15);
    public static readonly TimeSpan FirstRetry = TimeSpan.FromMinutes(1);
    public static readonly TimeSpan LongestRetry = TimeSpan.FromMinutes(15);

    public static readonly IReadOnlyList<string> Reasons = new[] { "Disruptive behavior", Cheating, BadRoom };

    public const string UnbanButton = "admin.players.unban";

    private const string Cheating = "Glitching / Exploits";
    private const string BadRoom = "Inappropriate room";
    private const string Working = "Working...";
    private const string NoPlayer = "Choose a player first.";
    private const string NoRoom = "The add-on does not know this room. Enter it again first.";

    private static readonly SpotlightChoice[] KnownActivities =
    {
        new("crescendo", "Crescendo"), new("crimson-cauldron", "Crimson Cauldron"), new("lost-skulls", "Isle of Lost Skulls"),
        new("golden-trophy", "Golden Trophy"), new("jumbotron", "Rise of Jumbotron"), new("rec-royale", "Rec Royale"),
        new("paintball", "Paintball"), new("laser-tag", "Laser Tag"), new("disc-golf", "Disc Golf"), new("bowling", "Bowling"),
        new("stunt-runner", "Stunt Runner"), new("dodgeball", "Dodgeball"), new("soccer", "Soccer"), new("paddleball", "Paddleball"),
        new("charades", "Charades")
    };

    private readonly LithiumStaffClient _client;
    private readonly IStaffWorld _world;
    private readonly Func<TimeSpan> _clock;
    private readonly ConcurrentQueue<Action> _arrived = new();
    private readonly ConfirmGuard _guard = new();
    private readonly Dictionary<StaffArea, string> _messages = new();
    private readonly HashSet<StaffArea> _busy = new();
    private CancellationTokenSource _session = new();
    private StaffArea? _waiting;
    private int _account = -1;
    private TimeSpan? _nextCheck;
    private TimeSpan _retry = FirstRetry;
    private TimeSpan _checkedAt;
    private bool _isChecking;
    private bool _wasStaff;
    private IReadOnlyList<SpotlightChoice> _activities = KnownActivities;
    private IReadOnlyList<StaffItem> _items = Array.Empty<StaffItem>();
    private string _itemQuery = "";
    private int _itemOffset;
    private int _item;
    private int _activity;
    private int _reason;

    public StaffDesk(LithiumStaffClient client, IStaffWorld world, Func<TimeSpan> clock, LithiumFeatureRegistry? registry = null) =>
        (_client, _world, _clock, Registry) = (client, world, clock, registry ?? Standard);

    public LithiumFeatureRegistry Registry { get; }

    public StaffSessionState State { get; } = new();

    public StaffTargets Targets { get; } = new();

    public int Version { get; private set; }

    public TimeSpan? Latency { get; private set; }

    public bool? AreSignUpsPaused { get; private set; }

    public int? HeldScores { get; private set; }

    public BanLength Length { get; private set; } = BanLength.Choices[0];

    public bool HasDiagnostics { get; private set; }

    public bool IsBusy => _busy.Count > 0;

    public bool IsChecking => _isChecking;

    public string Reason => Reasons[_reason];

    public SpotlightChoice Activity => _activities[_activity];

    public StaffItem? Item => _item < _items.Count ? _items[_item] : null;

    public CurrentRoom? Room => _world.Room;

    public bool CanUse(string feature) => Registry.IsFeatureVisible(feature, State);

    public string MessageOf(StaffArea area) => _messages.GetValueOrDefault(area, "");

    public void Tick()
    {
        var now = _clock();
        FollowLogin(now);
        while (_arrived.TryDequeue(out var action))
        {
            action();
        }

        if (_guard.HasExpired(now))
        {
            StopWaiting();
        }

        if (_nextCheck is not { } due || now < due || _isChecking)
        {
            return;
        }

        if (_world.ReadToken() is { } token)
        {
            Check(token);
        }
        else
        {
            _nextCheck = now + TokenInterval;
        }
    }

    public void SignOut()
    {
        Forget();
        (_account, _nextCheck, _retry, _wasStaff, Latency) = (-1, null, FirstRetry, false, null);
    }

    public void ToggleModPanel()
    {
        State.ToggleModPanel();
        Changed();
        if (State.IsModPanelExpanded)
        {
            FindPlayersHere(StaffArea.ModPlayer, isQuiet: true);
            RefreshModStatus();
        }
    }

    public void ToggleAdminPanel()
    {
        State.ToggleAdminPanel();
        Changed();
        if (State.IsAdminPanelExpanded)
        {
            FindPlayersHere(StaffArea.AdminBan, isQuiet: true);
            RefreshAdminStatus();
            RefreshHeldScores();
        }
    }

    public void RefreshModStatus() => Ask(ModStatus, StaffArea.ModServer, _client.GetModStatusAsync, status => Describe(status, isAdmin: false));

    public void RefreshAdminStatus() => Ask(AdminStatus, StaffArea.AdminServer, _client.GetAdminStatusAsync, status =>
    {
        AreSignUpsPaused = status.SignUpsPaused;
        if (status.Activities.Count > 0)
        {
            var chosen = Activity.Key;
            _activities = status.Activities;
            _activity = Math.Max(0, _activities.ToList().FindIndex(activity => activity.Key == chosen));
        }

        return Describe(status, isAdmin: true);
    });

    public void RefreshHeldScores() => Ask(CountHeldScores, StaffArea.AdminScores, _client.GetHeldScoresAsync, held =>
    {
        HeldScores = held.Total;
        return held.Total == 0 ? "Nothing to check." : "Open Quarantine on the admin website to decide.";
    });

    public void MovePlayer(int steps) => Change(() => Targets.Move(steps));

    public void MoveReason(int steps) => Change(() => _reason = Wrap(_reason + steps, Reasons.Count));

    public void MoveActivity(int steps) => Change(() => _activity = Wrap(_activity + steps, _activities.Count));

    public void Choose(BanLength length) => Change(() => Length = length);

    public void FindPlayersHere(StaffArea area, bool isQuiet = false)
    {
        if (!CanUse(FindPlayers))
        {
            return;
        }

        IReadOnlyList<StaffTarget> found;
        try
        {
            found = _world.FindPlayersHere();
        }
        catch (Exception)
        {
            Say(area, "The add-on could not read who is in this room. Use the search.");
            return;
        }

        AddTargets(found);
        if (!isQuiet || found.Count > 0)
        {
            Say(area, found.Count switch { 0 => "Nobody else is in this room.", 1 => "1 other player is here.", _ => $"{found.Count} other players are here." });
        }
    }

    public void Search(StaffArea area, string text)
    {
        if (StaffTargets.CleanName(text) is not { } query)
        {
            Say(area, "Type a username without spaces.");
            return;
        }

        Ask(FindPlayers, area, (token, cancel) => _client.SearchPlayersAsync(token, query, cancel), found =>
        {
            AddTargets(found);
            return found.Count switch { 0 => "No player has a name like that.", 1 => "1 player found.", _ => $"{found.Count} players found." };
        });
    }

    public void Warn() => OnPlayer(WarnPlayer, StaffArea.ModPlayer, player => $"warn @{player} for \"{Reason}\"", (player, reason) => (token, cancel) => _client.WarnAsync(token, player, reason, cancel));

    public void TempBan()
    {
        var length = Length;
        OnPlayer(TempBanPlayer, StaffArea.ModPlayer, player => $"ban @{player} for {BanLength.Describe(length.Minutes)}, reason \"{Reason}\"",
            (player, reason) => (token, cancel) => _client.TempBanAsync(token, player, length.Minutes, reason, cancel));
    }

    public void Ban() => OnPlayer(BanPlayer, StaffArea.AdminBan, player => $"ban @{player} forever, reason \"{Reason}\"", (player, reason) => (token, cancel) => _client.BanAsync(token, player, reason, cancel));

    public void Unban() => OnPlayer(BanPlayer, StaffArea.AdminBan, player => $"lift the ban of @{player}", (player, _) => (token, cancel) => _client.UnbanAsync(token, player, cancel), UnbanButton);

    public void Unlist()
    {
        if (Room is not { Id: { } id } room)
        {
            Say(StaffArea.ModRoom, NoRoom);
            return;
        }

        Act(UnlistRoom, UnlistRoom, StaffArea.ModRoom, $"hide {NameOf(room)} from the room lists", (token, cancel) => _client.UnlistRoomAsync(token, id, BadRoom, cancel));
    }

    public void ClearPlayerScore()
    {
        if (Room is not { Id: { } id } room)
        {
            Say(StaffArea.ModRoom, NoRoom);
            return;
        }

        OnPlayer(ClearScore, StaffArea.ModRoom, player => $"delete the scores of @{player} in {NameOf(room)}", (player, _) => (token, cancel) => _client.ClearScoreAsync(token, player, id, Cheating, null, cancel));
    }

    public void GiveTokens(int amount) => Act(GrantTokens, GrantTokens, StaffArea.AdminEconomy, null, (token, cancel) => _client.GrantTokensAsync(token, amount, null, cancel));

    public void GiveItem()
    {
        if (Item is not { } item)
        {
            Say(StaffArea.AdminEconomy, "Choose an item first.");
            return;
        }

        Act(GrantItem, GrantItem, StaffArea.AdminEconomy, null, (token, cancel) => _client.GrantItemAsync(token, item, null, cancel));
    }

    public void SearchItems(string text) => LoadItems(GameText.Clean(text, 60) ?? "", 0, takesLast: false);

    public void NextItem()
    {
        if (_item + 1 < _items.Count)
        {
            Change(() => _item++);
        }
        else if (_items.Count < LithiumStaffClient.ItemsPerPage)
        {
            LoadItems(_itemQuery, 0, takesLast: false);
        }
        else
        {
            LoadItems(_itemQuery, _itemOffset + LithiumStaffClient.ItemsPerPage, takesLast: false);
        }
    }

    public void PreviousItem()
    {
        if (_item > 0)
        {
            Change(() => _item--);
        }
        else if (_itemOffset > 0)
        {
            LoadItems(_itemQuery, _itemOffset - LithiumStaffClient.ItemsPerPage, takesLast: true);
        }
        else if (_items.Count == 0)
        {
            LoadItems(_itemQuery, 0, takesLast: false);
        }
        else
        {
            Say(StaffArea.AdminEconomy, "This is the first item.");
        }
    }

    public void ResetBoxCap() => Act(ResetDailyCap, ResetDailyCap, StaffArea.AdminRewards, null, (token, cancel) => _client.ResetDailyCapAsync(token, null, cancel));

    public void ApplySpotlight()
    {
        var choice = Activity;
        Act(SetSpotlight, SetSpotlight, StaffArea.AdminRewards, $"put the spotlight on {choice.Title} for everyone", (token, cancel) => _client.SetSpotlightAsync(token, choice, cancel), _ =>
        {
            RefreshAdminStatus();
            if (State.IsModPanelExpanded)
            {
                RefreshModStatus();
            }
        });
    }

    public void ClearMyScores()
    {
        if (Room is not { Id: { } id } room)
        {
            Say(StaffArea.AdminRewards, NoRoom);
            return;
        }

        Act(ClearOwnScores, ClearOwnScores, StaffArea.AdminRewards, $"delete your own scores in {NameOf(room)}", (token, cancel) => _client.ClearOwnScoresAsync(token, id, null, cancel));
    }

    public void SwitchSignUps()
    {
        if (AreSignUpsPaused is not { } isPaused)
        {
            Say(StaffArea.AdminSignUps, "The add-on does not know yet whether sign-ups are paused. Refresh the server status first.");
            return;
        }

        Act(ToggleSignUps, ToggleSignUps, StaffArea.AdminSignUps, isPaused ? "let players sign up again" : "stop all new sign-ups", (token, cancel) => _client.PauseSignUpsAsync(token, !isPaused, cancel), isDone =>
        {
            AreSignUpsPaused = isDone ? !isPaused : null;
            RefreshAdminStatus();
        });
    }

    public void SwitchDiagnostics()
    {
        HasDiagnostics = CanUse(DevDiagnostics) && !HasDiagnostics;
        if (HasDiagnostics)
        {
            _nextCheck = _clock();
        }

        Changed();
    }

    public bool IsWaitingFor(string action) => _guard.IsWaitingFor(action, _clock());

    public IReadOnlyList<string> DescribeDiagnostics() => !HasDiagnostics || !CanUse(DevDiagnostics) ? Array.Empty<string>() : new[]
    {
        $"Scene: {_world.Scene}",
        $"Room: {(Room is { } room ? $"{room.Name ?? "unnamed"} ({room.Id?.ToString(CultureInfo.InvariantCulture) ?? "no ID"})" : "unknown")}",
        $"Role: {State.Role}",
        $"Server: {(Latency is { } latency ? string.Create(CultureInfo.InvariantCulture, $"{latency.TotalMilliseconds:0} ms, checked {Math.Max(0, (_clock() - _checkedAt).TotalSeconds):0} s ago") : "no answer yet")}"
    };

    private static int Wrap(int index, int count) => (index % count + count) % count;

    private static string NameOf(CurrentRoom room) => room.Name is { } name ? $"{name} (room {room.Id})" : $"room {room.Id}";

    private static string Describe(StaffServerStatus status, bool isAdmin)
    {
        var parts = new List<string>
        {
            status.Online is { } online ? $"{online} online" : "online players unknown",
            status.Accounts is { } accounts ? string.Create(CultureInfo.InvariantCulture, $"{accounts:N0} accounts") : "accounts unknown",
            $"spotlight: {status.Spotlight ?? "unknown"}"
        };
        if (isAdmin)
        {
            parts.Add(status.SignUpsPaused switch { true => "sign-ups PAUSED", false => "sign-ups open", _ => "sign-ups unknown" });
            parts.Add(status.HasEmail switch { true => "email on", false => "email off", _ => "email unknown" });
        }

        return string.Join(", ", parts);
    }

    private void FollowLogin(TimeSpan now)
    {
        var account = _world.AccountId;
        if (account == _account || account <= 0 && _account <= 0)
        {
            return;
        }

        SignOut();
        if (account > 0)
        {
            (_account, _nextCheck) = (account, now);
        }
    }

    private void Check(SessionToken token)
    {
        var account = _account;
        _isChecking = true;
        Run(cancel => _client.CheckAsync(token, account, cancel), result =>
        {
            var now = _clock();
            (_isChecking, _checkedAt) = (false, now);
            if (result.Check == StaffCheck.Staff)
            {
                _wasStaff = true;
                (Latency, _retry, _nextCheck) = (result.Latency, FirstRetry, now + (HasDiagnostics ? DiagnosticsInterval : CheckInterval));
                if (State.Accept(result.Identity!))
                {
                    HasDiagnostics &= CanUse(DevDiagnostics);
                    Changed();
                }

                return;
            }

            Forget();
            if (result.Check == StaffCheck.Player && !_wasStaff)
            {
                _nextCheck = null;
                return;
            }

            // A server that restarts can answer 404 for a moment, so whoever was staff in this login is asked about again.
            _nextCheck = now + _retry;
            _retry = TimeSpan.FromTicks(Math.Min(_retry.Ticks * 2, LongestRetry.Ticks));
        });
    }

    private void Forget()
    {
        var wasStaff = State.Reset();
        _session.Cancel();
        _session = new CancellationTokenSource();
        _guard.Clear();
        _busy.Clear();
        _messages.Clear();
        Targets.Clear();
        (_waiting, _isChecking, HasDiagnostics, AreSignUpsPaused, HeldScores) = (null, false, false, null, null);
        (_items, _item, _itemOffset, _itemQuery) = (Array.Empty<StaffItem>(), 0, 0, "");
        if (wasStaff)
        {
            Changed();
        }
    }

    private void OnPlayer(string feature, StaffArea area, Func<string, string> describe, Func<string, string, Func<SessionToken, CancellationToken, Task<StaffReply<object>>>> send, string? variant = null)
    {
        if (Targets.Chosen is not { Username: { } player })
        {
            Say(area, NoPlayer);
            return;
        }

        Act(feature, variant ?? feature, area, describe(player), send(player, Reason));
    }

    private void Act(string feature, string button, StaffArea area, string? confirm, Func<SessionToken, CancellationToken, Task<StaffReply<object>>> send, Action<bool>? changed = null)
    {
        if (!CanUse(feature) || IsBlocked(area))
        {
            return;
        }

        if (confirm is not null && !_guard.Press(button, confirm, _clock()))
        {
            if (_waiting is { } other)
            {
                _messages.Remove(other);
                _waiting = null;
            }

            Say(area, $"Press again within {ConfirmGuard.Window.TotalSeconds:0} seconds to {confirm}.");
            _waiting = area;
            return;
        }

        Request(area, send, reply =>
        {
            // Without an answer it may still have worked, so what the panel shows could be old then too.
            if (reply.IsDone || reply.Outcome == StaffOutcome.Unknown)
            {
                changed?.Invoke(reply.IsDone);
            }

            Say(area, reply.Message);
        });
    }

    private void Ask<T>(string feature, StaffArea area, Func<SessionToken, CancellationToken, Task<StaffReply<T>>> send, Func<T, string> read)
        where T : class
    {
        if (CanUse(feature) && !IsBlocked(area))
        {
            Request(area, send, reply => Say(area, reply is { IsDone: true, Value: { } value } ? read(value) : reply.Message));
        }
    }

    private bool IsBlocked(StaffArea area) => _busy.Contains(area);

    private void Request<T>(StaffArea area, Func<SessionToken, CancellationToken, Task<StaffReply<T>>> send, Action<StaffReply<T>> show)
        where T : class
    {
        if (_world.AccountId != _account || _world.ReadToken() is not { } token)
        {
            SignOut();
            return;
        }

        Say(area, Working);
        _busy.Add(area);
        Run(cancel => send(token, cancel), reply =>
        {
            _busy.Remove(area);
            if (reply.Outcome == StaffOutcome.SignedOut)
            {
                Forget();
                _nextCheck = _clock() + TokenInterval;
                return;
            }

            if (reply.Outcome == StaffOutcome.Forbidden)
            {
                _nextCheck = _clock();
            }

            (Latency, _checkedAt) = (reply.Latency, _clock());
            show(reply);
        });
    }

    private void LoadItems(string query, int offset, bool takesLast) => Ask(GrantItem, StaffArea.AdminEconomy, (token, cancel) => _client.GetItemsAsync(token, query, offset, cancel), found =>
    {
        if (found.Count == 0 && offset > 0)
        {
            return "This is the last item.";
        }

        (_items, _itemQuery, _itemOffset, _item) = (found, query, offset, takesLast ? Math.Max(0, found.Count - 1) : 0);
        return found.Count == 0 ? "No item has a name like that." : "";
    });

    private void Run<T>(Func<CancellationToken, Task<T>> work, Action<T> arrived)
    {
        var session = _session;
        _ = Task.Run(async () =>
        {
            try
            {
                var result = await work(session.Token).ConfigureAwait(false);
                _arrived.Enqueue(() =>
                {
                    if (ReferenceEquals(session, _session))
                    {
                        arrived(result);
                    }
                });
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception)
            {
                _arrived.Enqueue(() =>
                {
                    if (ReferenceEquals(session, _session))
                    {
                        Forget();
                        _nextCheck = _clock() + LongestRetry;
                    }
                });
            }
        });
    }

    private void AddTargets(IReadOnlyList<StaffTarget> found)
    {
        if (found.Count > 0)
        {
            StopWaiting();
            Targets.Add(found);
        }
    }

    private void Say(StaffArea area, string message)
    {
        if (_waiting == area)
        {
            StopWaiting();
        }

        _messages[area] = message;
        Changed();
    }

    private void StopWaiting()
    {
        _guard.Clear();
        if (_waiting is { } area)
        {
            _messages.Remove(area);
            _waiting = null;
        }

        Changed();
    }

    private void Change(Action action)
    {
        StopWaiting();
        action();
        Changed();
    }

    private void Changed() => Version++;
}
