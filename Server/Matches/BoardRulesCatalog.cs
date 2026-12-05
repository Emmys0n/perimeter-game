using System.Text.Json;
using Perimeter.Server.Rooms;

namespace Perimeter.Server.Matches;

internal interface IBoardRulesCatalog
{
    IReadOnlyList<TileRule> Get(MatchConfiguration configuration);
}

internal sealed class BoardRulesCatalog : IBoardRulesCatalog
{
    private readonly IReadOnlyDictionary<(string Version, string Layout), IReadOnlyList<TileRule>> boards =
        new Dictionary<(string, string), IReadOnlyList<TileRule>>
    {
        [(MatchConfiguration.ClassicVersion, "compact")] = Read("BoardCompact", 32),
        [(MatchConfiguration.ClassicVersion, "large")] = Read("BoardLarge", 48),
        [(MatchConfiguration.PerimeterVersion, "perimeter")] = Read("BoardPerimeter", 40, true)
    };

    public IReadOnlyList<TileRule> Get(MatchConfiguration configuration)
    {
        if (!boards.TryGetValue((configuration.RulesetVersion, configuration.Layout), out var board) ||
            board.Count != configuration.CellCount)
            throw new InvalidOperationException("The saved match uses an unsupported board.");

        return board;
    }

    private static IReadOnlyList<TileRule> Read(string name, int expectedCount, bool standard = false)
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

        if (standard && (data.Cells[0].EffectId != "start" || data.Cells[10].EffectId != "penalty" ||
            data.Cells[20].EffectId != "room-corner" || data.Cells[30].EffectId != "send-to-penalty" ||
            data.Cells.Where(cell => cell.IsProperty).Any(cell => cell.BranchCost <= 0)))
            throw new InvalidOperationException($"Invalid corners or branch rules: {name}.");

        return Array.AsReadOnly(data.Cells);
    }

    private sealed record BoardFile(int SideLength, TileRule[] Cells);
}

internal sealed record TileRule(string Id, string? Group, int Price, int Rent, string? EffectId,
    int BranchCost = 0, int[]? BranchRents = null)
{
    public const int MaximumBranchLevel = 5;
    public bool IsProperty => !string.IsNullOrEmpty(Group);
    public bool IsValid => IsProperty
        ? Price > 0 && Rent >= 0 && string.IsNullOrEmpty(EffectId) && ValidBranchRules()
        : Price == 0 && Rent == 0 && BranchCost == 0 && BranchRents == null && !string.IsNullOrWhiteSpace(EffectId);

    public int RentAtLevel(int level) => level > 0 && BranchRents != null ? BranchRents[level - 1] : Rent;
    public int ValueAtLevel(int level) => Price + BranchCost * level;

    private bool ValidBranchRules() => (BranchCost == 0 && BranchRents == null) ||
        (BranchCost > 0 && BranchRents?.Length == MaximumBranchLevel && BranchRents[0] > Rent
            && BranchRents.Zip(BranchRents.Skip(1), (previous, next) => next > previous).All(increasing => increasing));
}
