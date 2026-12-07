using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Perimeter.Server.Matches;
using Perimeter.Server.Rooms;

namespace Perimeter.Server.Tests;

[TestClass]
public sealed class MarketBranchTests
{
    private static readonly IReadOnlyList<TileRule> Board = new BoardRulesCatalog().Get(MatchConfiguration.Perimeter);
    private static readonly MatchOptions Options = MatchOptions.MarketDefault;

    [TestMethod]
    public void EachMonopolyCanBuildOnceAndTheLimitSurvivesReloadAndDoubles()
    {
        var match = Create([new(1, 0), new(3, 0), new(6, 0), new(8, 0), new(9, 0)]);
        Assert.IsNull(match.Act(0, MatchAction.Improve, NoRoll, 1));
        Assert.IsNull(match.Act(0, MatchAction.Improve, NoRoll, 6));
        var restored = Create(JsonSerializer.Deserialize<MatchState>(JsonSerializer.Serialize(match.State))!);

        Assert.IsNull(restored.Act(0, MatchAction.Roll, () => new DiceRoll(1, 1)));
        Assert.AreEqual(MatchPhase.Roll, restored.State.Phase);
        Assert.AreEqual("branch_turn_limit", restored.Act(0, MatchAction.Improve, NoRoll, 3));
        Assert.AreEqual("branch_turn_limit", restored.Act(0, MatchAction.Improve, NoRoll, 8));
        Assert.AreEqual(Options.StartingCash - Board[1].BranchCost - Board[6].BranchCost, restored.State.Players[0].Balance);
    }

    [TestMethod]
    public void ConstructionResumesOnTheNextTurnStartingFromTheLowestLevel()
    {
        var match = Create([new(1, 0), new(3, 0)], MatchPhase.End);
        Assert.IsNull(match.Act(0, MatchAction.Improve, NoRoll, 1));
        Assert.IsNull(match.Act(0, MatchAction.End, NoRoll));
        Assert.IsNull(match.Act(1, MatchAction.Start, NoRoll));
        Assert.IsNull(match.Act(1, MatchAction.Roll, () => new DiceRoll(1, 2)));
        Assert.IsNull(match.Act(1, MatchAction.End, NoRoll));
        Assert.AreEqual(0, match.State.TurnIndex);
        Assert.IsNull(match.Act(0, MatchAction.Start, NoRoll));
        Assert.AreEqual("branch_even_build", match.Act(0, MatchAction.Improve, NoRoll, 1));
        Assert.IsNull(match.Act(0, MatchAction.Improve, NoRoll, 3));
        CollectionAssert.AreEqual(new[] { 1, 1 }, match.State.Properties.Select(property => property.Level).ToArray());
    }

    [TestMethod]
    public void APropertyCannotBeTradedInEitherDirectionUntilItsGroupsBranchesAreSold()
    {
        var match = Create([new(1, 0, Level: 2), new(3, 0)]);
        var developed = new TradeSide(0, [1]);
        var sameGroup = new TradeSide(0, [3]);
        var cash = new TradeSide(600, []);
        Assert.AreEqual("trade_branches", match.ProposeTrade(0, 1, developed, cash));
        Assert.AreEqual("trade_branches", match.ProposeTrade(1, 0, cash, sameGroup));
        Assert.AreEqual("not_your_turn", match.Act(1, MatchAction.SellBranch, NoRoll, 1));
        Assert.IsNull(match.Act(0, MatchAction.SellBranch, NoRoll, 1));
        Assert.AreEqual(1, match.State.Properties[0].Level);
        Assert.AreEqual(16000 + 150, match.State.Players[0].Balance);
        Assert.AreEqual("trade_branches", match.ProposeTrade(0, 1, sameGroup, cash));

        Assert.IsNull(match.Act(0, MatchAction.SellBranch, NoRoll, 1));
        Assert.AreEqual(0, match.State.Properties[0].Level);
        Assert.AreEqual(16000 + 300, match.State.Players[0].Balance);
        Assert.AreEqual("invalid_branch_sale", match.Act(0, MatchAction.SellBranch, NoRoll, 1));
        Assert.IsNull(match.ProposeTrade(0, 1, sameGroup, cash));
        Assert.IsNull(match.ResolveTrade(1, match.State.Trades!.Single().Id, accept: true));
        Assert.AreEqual(1, match.State.Properties.Single(property => property.Position == 3).Seat);
    }

    [TestMethod]
    public void AcceptingAnOfferRechecksTheGroupAndSellingDoesNotResetTheBuildLimit()
    {
        var match = Create([new(1, 0), new(3, 0)]);
        Assert.IsNull(match.ProposeTrade(0, 1, new TradeSide(0, [3]), new TradeSide(600, [])));
        var offerId = match.State.Trades!.Single().Id;
        Assert.IsNull(match.Act(0, MatchAction.Improve, NoRoll, 1));
        Assert.AreEqual("trade_branches", match.ResolveTrade(1, offerId, accept: true));
        Assert.IsNull(match.Act(0, MatchAction.SellBranch, NoRoll, 1));
        Assert.AreEqual("branch_turn_limit", match.Act(0, MatchAction.Improve, NoRoll, 3));
        Assert.IsNull(match.ResolveTrade(1, offerId, accept: true));
    }

    private static ClassicMatch Create(PropertyOwner[] properties, MatchPhase phase = MatchPhase.Roll)
    {
        var state = ClassicMatch.Create([new(0, 0), new(1, 1)], Options);
        state.Players[1] = state.Players[1] with { Position = 37 };
        return Create(state with { Phase = phase, Properties = properties });
    }

    private static ClassicMatch Create(MatchState state) => new(Board, Options, state, marketRules: true);
    private static DiceRoll NoRoll() => throw new AssertFailedException("This action should not roll dice.");
}
