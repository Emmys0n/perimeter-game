using System.Text.Json;
using Perimeter.Server.Rooms;

namespace Perimeter.Server.Matches;

internal interface IBoardRulesCatalog
{
    IReadOnlyList<TileRule> Get(MatchConfiguration configuration);
}

internal sealed class BoardRulesCatalog : IBoardRulesCatalog
{
    private readonly IReadOnlyDictionary<string, IReadOnlyList<TileRule>> classic = new Dictionary<string, IReadOnlyList<TileRule>>
    {
        ["compact"] = Read("BoardCompact", 32),
        ["large"] = Read("BoardLarge", 48)
    };

    public IReadOnlyList<TileRule> Get(MatchConfiguration configuration)
    {
        if (configuration.RulesetVersion != MatchConfiguration.ClassicVersion ||
            !classic.TryGetValue(configuration.Layout, out var board) || board.Count != configuration.CellCount)
            throw new InvalidOperationException("The saved match uses an unsupported board.");

        return board;
    }

    private static IReadOnlyList<TileRule> Read(string name, int expectedCount)
    {
        using var stream = typeof(BoardRulesCatalog).Assembly.GetManifestResourceStream($"Perimeter.Boards.{name}.json")
            ?? throw new InvalidOperationException($"Missing board rules: {name}.");
        var data = JsonSerializer.Deserialize<BoardFile>(stream, JsonSerializerOptions.Web);
        if (data?.Cells == null || data.SideLength < 3 || data.Cells.Length != expectedCount
            || (data.SideLength - 1) * 4 != expectedCount
            || data.Cells.Any(cell => cell == null || string.IsNullOrWhiteSpace(cell.Id) || !cell.IsValid)
            || data.Cells.Count(cell => cell.EffectId == "penalty") != 1
            || data.Cells.Select(cell => cell.Id).Distinct(StringComparer.Ordinal).Count() != expectedCount)
            throw new InvalidOperationException($"Invalid board rules: {name}.");

        return Array.AsReadOnly(data.Cells);
    }

    private sealed record BoardFile(int SideLength, TileRule[] Cells);
}

internal sealed record TileRule(string Id, string? Group, int Price, int Rent, string? EffectId)
{
    public bool IsProperty => !string.IsNullOrEmpty(Group);
    public bool IsValid => IsProperty
        ? Price > 0 && Rent >= 0 && string.IsNullOrEmpty(EffectId)
        : Price == 0 && Rent == 0 && !string.IsNullOrWhiteSpace(EffectId);
}
