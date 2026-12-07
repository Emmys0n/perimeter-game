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
    IReadOnlyList<CosmeticItem> Rewards { get; }
}

internal sealed record CosmeticItem(string Category, string Id)
{
    public const string Dice = "dice";
    public const string Cells = "cells";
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
        Rewards = dice.Select(id => new CosmeticItem(CosmeticItem.Dice, id))
            .Concat(cells.Select(id => new CosmeticItem(CosmeticItem.Cells, id)))
            .Where(item => item.Id != CosmeticSelection.DefaultId).ToArray();
    }

    public IReadOnlyList<CosmeticItem> Rewards { get; }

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
