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
    IReadOnlyList<CosmeticCard> Cards { get; }
    IReadOnlyList<CosmeticCard> StarterRewards { get; }
    int RarityWeight(string rarity);
}

internal sealed record CosmeticItem(string Category, string Id)
{
    public const string Dice = "dice";
    public const string Cells = "cells";
}

internal sealed record CosmeticCard(string Category, string Id, string Rarity)
{
    public CosmeticItem Key() => new(Category, Id);
}

internal sealed class CosmeticCatalog : ICosmeticCatalog
{
    private readonly HashSet<string> dice;
    private readonly HashSet<string> cells;
    private readonly Dictionary<string, int> rarityWeights;

    public CosmeticCatalog()
    {
        using var data = typeof(CosmeticCatalog).Assembly.GetManifestResourceStream("Perimeter.MatchCosmetics.json")
            ?? throw new InvalidOperationException("Missing cosmetic catalog.");
        var catalog = JsonSerializer.Deserialize<Catalog>(data, JsonSerializerOptions.Web)
            ?? throw new InvalidOperationException("Missing cosmetic entries.");
        dice = ReadIds(catalog.Dice);
        cells = ReadIds([.. catalog.Cells, .. catalog.StarterBox.Cells]);
        rarityWeights = catalog.Rarities.ToDictionary(entry => entry.Id, entry => entry.Weight, StringComparer.Ordinal);
        StarterRewards = catalog.StarterBox.Cells.Select(entry =>
            new CosmeticCard(CosmeticItem.Cells, entry.Id, entry.Rarity)).ToArray();
        Cards = catalog.Dice.Select(entry => new CosmeticCard(CosmeticItem.Dice, entry.Id, entry.Rarity))
            .Concat(catalog.Cells.Select(entry => new CosmeticCard(CosmeticItem.Cells, entry.Id, entry.Rarity)))
            .Concat(StarterRewards).ToArray();
        if (rarityWeights.Values.Any(weight => weight <= 0) || Cards.Any(card => !rarityWeights.ContainsKey(card.Rarity)))
            throw new InvalidOperationException("The cosmetic catalog has missing rarities or invalid weights.");
    }

    public IReadOnlyList<CosmeticCard> Cards { get; }
    public IReadOnlyList<CosmeticCard> StarterRewards { get; }
    public int RarityWeight(string rarity) => rarityWeights[rarity];

    public bool Contains(CosmeticSelection selection) => dice.Contains(selection.Dice) && cells.Contains(selection.Cells);

    private static HashSet<string> ReadIds(Entry[] entries)
    {
        var ids = entries.Select(entry => entry.Id).ToHashSet(StringComparer.Ordinal);
        if (ids.Count != entries.Length || !ids.Contains(CosmeticSelection.DefaultId))
            throw new InvalidOperationException("The cosmetic catalog has duplicate entries or lacks a default.");
        return ids;
    }

    private sealed record Catalog(Entry[] Dice, Entry[] Cells, RarityEntry[] Rarities, Box StarterBox);
    private sealed record Box(Entry[] Cells);
    private sealed record Entry(string Id, string Rarity);
    private sealed record RarityEntry(string Id, int Weight);
}
