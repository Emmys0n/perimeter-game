namespace Perimeter.Server.Rooms;

internal sealed record RoomMode(string Id, string Name, int TeamCount, int TeamSize)
{
    public bool Teams => TeamCount > 0;
    public int Capacity => Teams ? TeamCount * TeamSize : 10;
    public int MinimumPlayers => Teams ? Capacity : 2;
    public string Notation => Teams ? string.Join("×", Enumerable.Repeat(TeamSize, TeamCount)) : "2–10";
}

internal sealed record RoomChoice(string Id, string Name);

internal static class RoomCatalog
{
    private static readonly RoomMode[] Modes =
    [
        new("free", "Каждый сам за себя", 0, 1),
        new("pairs-2", "2 команды по 2", 2, 2),
        new("pairs-3", "3 команды по 2", 3, 2),
        new("pairs-4", "4 команды по 2", 4, 2),
        new("pairs-5", "5 команд по 2", 5, 2),
        new("triples-2", "2 команды по 3", 2, 3),
        new("triples-3", "3 команды по 3", 3, 3)
    ];

    private static readonly RoomChoice[] Themes =
    [
        new("city", "Городские бизнесы"),
        new("space", "Космические колонии")
    ];

    private static readonly RoomChoice[] Corners =
    [
        new("park", "Парк"),
        new("roulette", "Русская рулетка"),
        new("jackpot", "Джекпот"),
        new("teleport", "Телепорт")
    ];

    public static IReadOnlyList<RoomMode> AvailableModes { get; } = Array.AsReadOnly(Modes);
    public static IReadOnlyList<RoomChoice> AvailableThemes { get; } = Array.AsReadOnly(Themes);
    public static IReadOnlyList<RoomChoice> AvailableCorners { get; } = Array.AsReadOnly(Corners);

    public static RoomMode? FindMode(string id) => Array.Find(Modes, mode => mode.Id == id);
    public static bool HasTheme(string id) => Array.Exists(Themes, theme => theme.Id == id);
    public static bool HasCorner(string id) => Array.Exists(Corners, corner => corner.Id == id);
}
