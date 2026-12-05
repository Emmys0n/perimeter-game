using System.Text.Json;
using Perimeter.Server.Rooms;

namespace Perimeter.Server.Matches;

internal interface IBoardRulesCatalog
{
    IReadOnlyList<TileRule> Get(MatchConfiguration configuration);
    IReadOnlyList<ChanceCard> GetEvents(MatchConfiguration configuration);
}

internal sealed class BoardRulesCatalog : IBoardRulesCatalog
{
    private readonly IReadOnlyDictionary<(string Version, string Layout), BoardRules> boards =
        new Dictionary<(string, string), BoardRules>
    {
        [(MatchConfiguration.ClassicVersion, "compact")] = Read("BoardCompact", 32),
        [(MatchConfiguration.ClassicVersion, "large")] = Read("BoardLarge", 48),
        [(MatchConfiguration.PerimeterLegacyVersion, "perimeter")] = Read("BoardPerimeter", 40, true),
        [(MatchConfiguration.PerimeterEventsVersion, "perimeter")] = Read("BoardPerimeterEvents", 40, true, true),
        [(MatchConfiguration.PerimeterSplitVersion, "perimeter")] = Read("BoardPerimeterSplitCorner", 41, true, true),
        [(MatchConfiguration.PerimeterReleaseVersion, "perimeter")] = Read("BoardPerimeterReleaseCorner", 40, true, true),
        [(MatchConfiguration.PerimeterVersion, "perimeter")] = Read("BoardMarket", 40, true, true)
    };

    public IReadOnlyList<TileRule> Get(MatchConfiguration configuration) => Find(configuration).Tiles;
    public IReadOnlyList<ChanceCard> GetEvents(MatchConfiguration configuration) => Find(configuration).Events;

    private BoardRules Find(MatchConfiguration configuration)
    {
        if (!boards.TryGetValue((configuration.RulesetVersion, configuration.Layout), out var board) ||
            board.Tiles.Count != configuration.CellCount)
            throw new InvalidOperationException("The saved match uses an unsupported board.");

        return board;
    }

    private static BoardRules Read(string name, int expectedCount, bool standard = false, bool withEvents = false)
    {
        using var stream = typeof(BoardRulesCatalog).Assembly.GetManifestResourceStream($"Perimeter.Boards.{name}.json")
            ?? throw new InvalidOperationException($"Missing board rules: {name}.");
        var data = JsonSerializer.Deserialize<BoardFile>(stream, JsonSerializerOptions.Web);
        var splitCorner = data?.SplitJailCorner == true;
        var extraPositions = splitCorner ? 1 : 0;
        if (data?.Cells == null || data.SideLength < 3 || data.Cells.Length != expectedCount
            || (data.SideLength - 1) * 4 + extraPositions != expectedCount
            || data.Cells.Any(cell => cell == null || string.IsNullOrWhiteSpace(cell.Id) || !cell.IsValid)
            || data.Cells.Count(cell => cell.IsDetention) != 1
            || data.Cells.Select(cell => cell.Id).Distinct(StringComparer.Ordinal).Count() != expectedCount)
            throw new InvalidOperationException($"Invalid board rules: {name}.");

        var edge = data.SideLength - 1;
        if (standard && (data.Cells[0].EffectId != "start" || !data.Cells[edge].IsDetention ||
            (splitCorner && data.Cells[edge + 1].EffectId != "corner-rest") ||
            data.Cells[edge * 2 + extraPositions].EffectId != "room-corner" ||
            data.Cells[edge * 3 + extraPositions].EffectId != "send-to-penalty" ||
            data.Cells.Where(cell => cell.IsProperty && cell.BranchCost <= 0).Any(cell =>
                data.GroupRents?.Any(rule => rule.Group == cell.Group) != true)))
            throw new InvalidOperationException($"Invalid corners or branch rules: {name}.");

        var cards = data.EventCards ?? [];
        if (withEvents && (cards.Length == 0 || cards.Any(card => card == null || !card.IsValid(expectedCount)) ||
            cards.Select(card => card.Id).Distinct(StringComparer.Ordinal).Count() != cards.Length))
            throw new InvalidOperationException($"Invalid chance cards: {name}.");

        var groupRents = data.GroupRents ?? [];
        if (groupRents.Any(rule => rule == null || string.IsNullOrWhiteSpace(rule.Group) ||
            rule.Amounts is not { Length: > 0 } amounts || amounts.Length != data.Cells.Count(cell => cell.Group == rule.Group) ||
            amounts.Any(amount => amount <= 0) || data.Cells.Any(cell => cell.Group == rule.Group && cell.BranchCost != 0)) ||
            groupRents.Select(rule => rule.Group).Distinct(StringComparer.Ordinal).Count() != groupRents.Length)
            throw new InvalidOperationException($"Invalid group rent rules: {name}.");

        var rules = data.Cells.Select(cell => cell with { GroupRent = groupRents.FirstOrDefault(rule => rule.Group == cell.Group) }).ToArray();
        return new BoardRules(Array.AsReadOnly(rules), Array.AsReadOnly(cards));
    }

    private sealed record BoardFile(int SideLength, TileRule[] Cells, ChanceCard[]? EventCards = null, bool SplitJailCorner = false,
        GroupRentRule[]? GroupRents = null);
    private sealed record BoardRules(IReadOnlyList<TileRule> Tiles, IReadOnlyList<ChanceCard> Events);
}

internal sealed record TileRule(string Id, string? Group, int Price, int Rent, string? EffectId,
    int BranchCost = 0, int[]? BranchRents = null, int? Fee = null)
{
    public const int MaximumBranchLevel = 5;
    public bool IsProperty => !string.IsNullOrEmpty(Group);
    public bool IsDetention => EffectId is "detention" or "penalty" or "detention-release";
    public GroupRentRule? GroupRent { get; init; }
    public bool IsValid => IsProperty
        ? Price > 0 && Rent >= 0 && Fee == null && string.IsNullOrEmpty(EffectId) && ValidBranchRules()
        : Price == 0 && Rent == 0 && BranchCost == 0 && BranchRents == null && !string.IsNullOrWhiteSpace(EffectId)
            && (Fee == null || (EffectId is "fee" or "diamond" && Fee > 0));

    public int RentAtLevel(int level) => level > 0 && BranchRents != null ? BranchRents[level - 1] : Rent;
    public int ValueAtLevel(int level) => Price + BranchCost * level;

    private bool ValidBranchRules() => (BranchCost == 0 && BranchRents == null) ||
        (BranchCost > 0 && BranchRents?.Length == MaximumBranchLevel && BranchRents[0] > Rent
            && BranchRents.Zip(BranchRents.Skip(1), (previous, next) => next > previous).All(increasing => increasing));
}

internal sealed record GroupRentRule(string Group, bool MultiplyByDice, int[] Amounts);

internal readonly record struct RentQuote(int Amount, bool MultiplyByDice = false)
{
    public static RentQuote For(IReadOnlyList<TileRule> board, PropertyOwner property, IReadOnlyList<PropertyOwner> properties)
    {
        if (property.Mortgaged) return new RentQuote(0);
        var tile = board[property.Position];
        if (tile.GroupRent is not { } rule) return new RentQuote(tile.RentAtLevel(property.Level));

        var count = properties.Count(item => item.Seat == property.Seat && board[item.Position].Group == tile.Group);
        return new RentQuote(rule.Amounts[count - 1], rule.MultiplyByDice);
    }

    public int ChargeFor(DiceRoll? dice) => MultiplyByDice ? Amount * (dice == null ? 0 : dice.First + dice.Second) : Amount;
}
