namespace Perimeter.Server.Matches;

internal static class BranchRules
{
    public static string? BuildBlocker(IReadOnlyList<TileRule> board, MatchState state, PropertyOwner property, bool marketRules)
    {
        var tile = board[property.Position];
        if (tile.BranchCost <= 0 || property.Mortgaged) return "invalid_branch";
        if (property.Level >= TileRule.MaximumBranchLevel) return "branch_limit";

        var group = state.Properties.Where(other => other.Seat == property.Seat && board[other.Position].Group == tile.Group).ToArray();
        if (group.Length != board.Count(cell => cell.Group == tile.Group)) return "branch_group_required";
        if (marketRules && state.BuiltGroups?.Contains(tile.Group) == true) return "branch_turn_limit";
        if (marketRules && group.Any(other => other.Level < property.Level)) return "branch_even_build";
        if (state.Debts?.Any(debt => debt.Seat == property.Seat) == true) return "branch_debt";
        if (state.Players[state.TurnIndex].Balance < tile.BranchCost) return "insufficient_funds";
        return null;
    }

    public static int SalePrice(TileRule tile, PropertyOwner property) =>
        property.Level > 0 && tile.BranchCost > 0 ? Math.Max(1, tile.BranchCost / 2) : 0;

    public static bool HasBranchesInGroup(IReadOnlyList<TileRule> board, IReadOnlyList<PropertyOwner> properties, PropertyOwner property)
    {
        var group = board[property.Position].Group;
        return properties.Any(other => other.Seat == property.Seat && other.Level > 0 && board[other.Position].Group == group);
    }
}
