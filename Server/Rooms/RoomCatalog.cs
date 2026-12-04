using System.Text.Json;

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

    public const string DefaultTheme = "city";
    private static readonly RoomChoice[] Themes = LoadThemes();

    private static readonly RoomChoice[] Corners =
    [
        new("park", "Парк"),
        new("roulette", "Русская рулетка"),
        new("jackpot", "Джекпот"),
        new("teleport", "Телепорт")
    ];

    private static readonly RoomChoice[] Layouts =
    [
        new("auto", "Авто"),
        new("compact", "Компактное"),
        new("large", "Большое")
    ];

    public static IReadOnlyList<RoomMode> AvailableModes { get; } = Array.AsReadOnly(Modes);
    public static IReadOnlyList<RoomChoice> AvailableThemes { get; } = Array.AsReadOnly(Themes);
    public static IReadOnlyList<RoomChoice> AvailableCorners { get; } = Array.AsReadOnly(Corners);
    public static IReadOnlyList<RoomChoice> AvailableLayouts { get; } = Array.AsReadOnly(Layouts);

    public static RoomMode? FindMode(string id) => Array.Find(Modes, mode => mode.Id == id);
    public static bool HasTheme(string id) => Array.Exists(Themes, theme => theme.Id == id);
    public static bool HasCorner(string id) => Array.Exists(Corners, corner => corner.Id == id);
    public static bool HasLayout(string id) => Array.Exists(Layouts, layout => layout.Id == id);

    private static RoomChoice[] LoadThemes()
    {
        const string prefix = "Perimeter.BoardSkins.";
        var assembly = typeof(RoomCatalog).Assembly;
        var themes = new List<RoomChoice>();
        foreach (var resource in assembly.GetManifestResourceNames())
        {
            if (!resource.StartsWith(prefix, StringComparison.Ordinal) || !resource.EndsWith(".json", StringComparison.Ordinal))
                continue;

            var id = resource[prefix.Length..^".json".Length];
            using var stream = assembly.GetManifestResourceStream(resource)!;
            using var document = JsonDocument.Parse(stream);
            var name = document.RootElement.GetProperty("name").GetString();
            if (string.IsNullOrWhiteSpace(name) || id.Length == 0
                || !id.All(character => char.IsAsciiLetterLower(character) || char.IsAsciiDigit(character) || character == '-'))
                throw new InvalidOperationException($"Invalid board skin '{id}'.");

            themes.Add(new RoomChoice(id, name));
        }

        if (!themes.Exists(theme => theme.Id == DefaultTheme))
            throw new InvalidOperationException("The default board skin is missing.");

        return themes.OrderBy(theme => theme.Id != DefaultTheme).ThenBy(theme => theme.Id, StringComparer.Ordinal).ToArray();
    }
}
