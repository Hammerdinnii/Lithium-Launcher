using System.Diagnostics;
using System.Text;
using UnityEngine;
using UnityEngine.SceneManagement;
using Accounts = MKKJLGPDDKJ;
using Login = NOFHIODEAHA;

namespace LithiumGameplay;

// Reads the login, the room and the players from the running game. It changes nothing in them.
internal sealed class GameWorld : IStaffWorld
{
    private const string LoadStampName = "RL_LastRoomLoadStartTime";

    private static readonly TimeSpan RoomInterval = TimeSpan.FromSeconds(1);

    private readonly Stopwatch _sinceCheck = Stopwatch.StartNew();
    private readonly RoomTracker _rooms = new();
    private bool _isInGame;

    public GameWorld() => ReadRoom(_rooms);

    // The game has to set up its login by itself first, so nothing asks for it before the first room is there.
    public int AccountId
    {
        get
        {
            if (!_isInGame && _sinceCheck.Elapsed >= RoomInterval)
            {
                _sinceCheck.Restart();
                _isInGame = Room is not null;
            }

            return _isInGame ? Accounts.MNJIAALEJGP : -1;
        }
    }

    public string Scene => SceneManager.GetActiveScene().name;

    public CurrentRoom? Room
    {
        get
        {
            ReadRoom(_rooms);
            return _rooms.Current;
        }
    }

    public static void ReadRoom(RoomTracker rooms) => rooms.Update(
        PlayerPrefs.GetString("RL_LastLoadedRoomId", ""),
        PlayerPrefs.GetString("RL_LastLoadedRoomName", ""),
        PlayerPrefs.GetString(LoadStampName, ""));

    // The game hands out a short-lived copy of its login for every request. Dispose wipes that copy, the same way the game does it.
    public SessionToken? ReadToken()
    {
        if (!Login.LPEEPHBCCMM)
        {
            return null;
        }

        var copy = Login.PCBILGBKEEG();
        try
        {
            var (buffer, length) = (copy.EKJCBGGAFCG, copy.ODCOGNPDKPM);
            if (buffer is null || length <= 0 || length > buffer.Length)
            {
                return null;
            }

            var bytes = new byte[length];
            try
            {
                for (var index = 0; index < length; index++)
                {
                    bytes[index] = buffer[index];
                }

                return SessionToken.Create(Encoding.UTF8.GetString(bytes));
            }
            finally
            {
                Array.Clear(bytes);
            }
        }
        finally
        {
            copy.Dispose();
        }
    }

    public RunSigns ReadSigns()
    {
        var (own, stamp) = (AccountId, PlayerPrefs.GetString(LoadStampName, ""));
        if (own <= 0)
        {
            return new RunSigns(false, 0, stamp);
        }

        var ids = ReadPlayerIds();
        var isHere = ids.Remove(own);
        return new RunSigns(isHere, ids.Count + 1, stamp);
    }

    public IReadOnlyList<StaffTarget> FindPlayersHere()
    {
        var found = new List<StaffTarget>();
        var ids = ReadPlayerIds();
        ids.Remove(AccountId);
        foreach (var id in ids)
        {
            if (Accounts.PBHJFJIHNMK(id, out var account) && account is not null && StaffTargets.CleanName(account.IFLBINMGADC?.ToString()) is { } name)
            {
                found.Add(new StaffTarget(name, id));
            }
        }

        return found;
    }

    private static HashSet<int> ReadPlayerIds()
    {
        var ids = new HashSet<int>();
        var players = new Il2CppSystem.Collections.Generic.List<Player>(Player.GetAllPlayers(false));
        for (var index = 0; index < players.Count; index++)
        {
            var player = players[index];
            if (player != null && player.BFDJCMEJFIH is > 0 and var id)
            {
                ids.Add(id);
            }
        }

        return ids;
    }
}
