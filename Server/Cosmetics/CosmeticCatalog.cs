using System.Text.Json;

namespace Perimeter.Server.Cosmetics;

internal sealed record CosmeticSelection(string Dice, string Cells)
{
    public const string DefaultId = "classic";
    public static CosmeticSelection Default { get; } = new(DefaultId, DefaultId);
}

internal interface ICosmeticCatalog
{
    bool Contains(CosmeticSelection selection);
}

internal sealed class CosmeticCatalog : ICosmeticCatalog
{
    private readonly HashSet<string> dice;
    private readonly HashSet<string> cells;

    public CosmeticCatalog()
    {
        using var data = typeof(CosmeticCatalog).Assembly.GetManifestResourceStream("Perimeter.MatchCosmetics.json")
            ?? throw new InvalidOperationException("Missing cosmetic catalog.");
        var catalog = JsonSerializer.Deserialize<Catalog>(data, JsonSerializerOptions.Web)
            ?? throw new InvalidOperationException("Missing cosmetic entries.");
        dice = ReadIds(catalog.Dice);
        cells = ReadIds(catalog.Cells);
    }

    public bool Contains(CosmeticSelection selection) => dice.Contains(selection.Dice) && cells.Contains(selection.Cells);

    private static HashSet<string> ReadIds(Entry[] entries)
    {
        var ids = entries.Select(entry => entry.Id).ToHashSet(StringComparer.Ordinal);
        if (ids.Count != entries.Length || !ids.Contains(CosmeticSelection.DefaultId))
            throw new InvalidOperationException("The cosmetic catalog has duplicate entries or lacks a default.");
        return ids;
    }

    private sealed record Catalog(Entry[] Dice, Entry[] Cells);
    private sealed record Entry(string Id);
}
