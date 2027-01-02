namespace LithiumGameplay;

public enum PlaceKind
{
    Between,
    Hub,
    Room,
    Timed
}

public sealed record GamePlace(string Id, string Title, PlaceKind Kind, bool IsEntrance = false)
{
    public bool IsTimed => Kind == PlaceKind.Timed;
}

public static class GamePlaces
{
    private const int MaxTitleLength = 30;
    private const string QuestRoom = "Quest_";
    private const string StuntCourse = "StuntRunner_Course";

    private static readonly GamePlace GoldenTrophy = new("GoldenTrophy", "Golden Trophy", PlaceKind.Timed);
    private static readonly GamePlace StuntRunner = new("StuntRunner", "Stunt Runner", PlaceKind.Timed);

    private static readonly (string Prefix, GamePlace Place)[] Campaigns =
    {
        ("Quest_Goblin2_", new GamePlace("CrimsonCauldron", "Crimson Cauldron", PlaceKind.Timed)),
        ("Quest_Scifi_", new GamePlace("Jumbotron", "Rise of Jumbotron", PlaceKind.Timed)),
        ("Quest_Pirate1_", new GamePlace("LostSkulls", "Isle of Lost Skulls", PlaceKind.Timed)),
        ("Quest_Dracula1_", new GamePlace("Crescendo", "Crescendo", PlaceKind.Timed))
    };

    private static readonly HashSet<string> GoldenTrophyRooms = new(StringComparer.OrdinalIgnoreCase)
    {
        "additive", "Foyer", "Armory", "Hallway1", "Hallway2", "Hallway3", "Hallway4", "Hallway5", "DeadIsland", "Library", "Battlefield", "Cafeteria"
    };

    private static readonly Dictionary<string, GamePlace> Places = CreatePlaces();

    public static GamePlace Find(string? scene)
    {
        var name = (scene ?? "").Trim();
        if (Places.TryGetValue(name, out var place))
        {
            return place;
        }

        if (name.StartsWith(QuestRoom, StringComparison.OrdinalIgnoreCase))
        {
            var isEntrance = name.EndsWith("_additive", StringComparison.OrdinalIgnoreCase);
            foreach (var (prefix, campaign) in Campaigns)
            {
                if (name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                {
                    return campaign with { IsEntrance = isEntrance };
                }
            }

            if (GoldenTrophyRooms.Contains(name[QuestRoom.Length..]))
            {
                return GoldenTrophy with { IsEntrance = isEntrance };
            }
        }

        return name.StartsWith(StuntCourse, StringComparison.OrdinalIgnoreCase)
            ? StuntRunner
            : new GamePlace(name, Describe(name), PlaceKind.Room);
    }

    private static string Describe(string scene)
    {
        var words = new System.Text.StringBuilder();
        for (var index = 0; index < scene.Length; index++)
        {
            var character = scene[index];
            if (index > 0 && char.IsUpper(character) && char.IsLower(scene[index - 1]))
            {
                words.Append(' ');
            }

            words.Append(character is '_' or '-' ? ' ' : character);
        }

        return GameText.Clean(words.ToString(), MaxTitleLength) is { } title ? char.ToUpperInvariant(title[0]) + title[1..] : "Unknown room";
    }

    private static Dictionary<string, GamePlace> CreatePlaces()
    {
        var places = new Dictionary<string, GamePlace>(StringComparer.OrdinalIgnoreCase);
        void Add(PlaceKind kind, string id, string title, params string[] scenes)
        {
            foreach (var scene in scenes)
            {
                places.Add(scene, new GamePlace(id, title, kind));
            }
        }

        Add(PlaceKind.Between, "Loading", "Loading", "", "empty", "main_root", "late_main_root");
        Add(PlaceKind.Hub, "TitleScreen", "Title screen", "TitleScreen", "LogoutScene", "registration");
        Add(PlaceKind.Hub, "DormRoom", "Dorm Room", "dormroom2");
        Add(PlaceKind.Hub, "RecCenter", "Rec Center", "reccenter");
        Add(PlaceKind.Room, "Paintball", "Paintball", "paintball", "paintball2_open", "Paintball_Castle", "Paintball_ClearCut", "Paintball_Dam", "DriveIn");
        Add(PlaceKind.Room, "LaserTag", "Laser Tag", "Arena_Hangar3", "Arena_Cyberjunk_City");
        Add(PlaceKind.Room, "Dodgeball", "Dodgeball", "dodgeball");
        Add(PlaceKind.Room, "Paddleball", "Paddleball", "paddleball");
        Add(PlaceKind.Room, "Soccer", "Soccer", "soccer");
        Add(PlaceKind.Room, "Bowling", "Bowling", "BowlingAlley");
        Add(PlaceKind.Room, "DiscGolf", "Disc Golf", "discgolf", "Discgolf_Propulsion");
        Add(PlaceKind.Room, "Charades", "3D Charades", "charades", "charades_theinkspace");
        Add(PlaceKind.Room, "TheInkSpace", "The Ink Space", "the_ink_space");
        Add(PlaceKind.Room, "RecRoyale", "Rec Royale", "RecRoyale_Frontier");
        Add(PlaceKind.Room, "RecRally", "Rec Rally", "RecRally_Chaparral");
        Add(PlaceKind.Room, "Lounge", "The Lounge", "eventroom");
        Add(PlaceKind.Room, "Park", "Park", "Park");
        Add(PlaceKind.Room, "PerformanceHall", "Performance Hall", "PerformanceHall");
        Add(PlaceKind.Room, "MakerRoom", "Maker Room", "Basement");
        Add(PlaceKind.Room, "ARRoom", "AR Room", "AR_room");
        Add(PlaceKind.Room, "StuntRunnerLobby", "Stunt Runner lobby", "StuntRunner_Lobby");
        Add(PlaceKind.Room, "StuntRunnerBaseRoom", "Stunt Runner base room", "StuntRunner_Baseroom");
        places.Add("StuntRunner_additive", StuntRunner with { IsEntrance = true });
        return places;
    }
}
