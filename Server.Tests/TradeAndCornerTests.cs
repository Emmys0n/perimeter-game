using Microsoft.VisualStudio.TestTools.UnitTesting;
using Perimeter.Server.Matches;
using Perimeter.Server.Rooms;

namespace Perimeter.Server.Tests;

[TestClass]
public sealed class TradeAndCornerTests
{
    private static readonly MatchOptions Options = MatchOptions.Default with { LapBonus = 0, BoardFee = 42, RouletteStake = 75 };
    private static readonly TileRule[] Board = Enumerable.Range(0, 16).Select(index => index switch
    {
        2 => new TileRule("seller", "group", 100, 20, null),
        3 => new TileRule("buyer", "group", 150, 25, null),
        4 => new TileRule("fee", null, 0, 0, "fee"),
        8 => new TileRule("jail", null, 0, 0, "penalty"),
        12 => new TileRule("go-to-jail", null, 0, 0, "send-to-penalty"),
        _ => new TileRule("park-" + index, null, 0, 0, "park")
    }).ToArray();

    [TestMethod]
    [DataRow(49, false)]
    [DataRow(50, true)]
    [DataRow(200, true)]
    [DataRow(201, false)]
    public void OpponentTradeUsesInclusiveRatioBounds(int cash, bool allowed)
    {
        var match = TradingMatch();
        var error = match.ProposeTrade(1, 0, new(cash, []), new(0, [2]));
        if (!allowed)
        {
            Assert.AreEqual("unbalanced_trade", error);
            return;
        }
        Assert.IsNull(error);
        var id = match.State.Trades!.Single().Id;
        Assert.IsNull(match.ResolveTrade(0, id, true));
        Assert.AreEqual(new PropertyOwner(2, 1), match.State.Properties.Single(property => property.Position == 2));
        Assert.AreEqual(1500 + cash, match.State.Players[0].Balance);
        Assert.AreEqual(1500 - cash, match.State.Players[1].Balance);
    }

    [TestMethod]
    public void AlliesCanExchangeWithoutARatioAndMortgageFollowsTheProperty()
    {
        var match = TradingMatch(allies: true);
        match.State.Properties[0] = match.State.Properties[0] with { Mortgaged = true };
        Assert.IsNull(match.ProposeTrade(0, 1, new(0, [2]), new(1, [])));
        Assert.IsNull(match.ResolveTrade(1, match.State.Trades!.Single().Id, true));
        Assert.AreEqual(new PropertyOwner(2, 1, true), match.State.Properties[0]);
        Assert.AreEqual(1501, match.State.Players[0].Balance);
    }

    [TestMethod]
    public void BothSidesCanSendCashAndPropertyInOneTransaction()
    {
        var match = TradingMatch();
        Assert.IsNull(match.ProposeTrade(0, 1, new(60, [2]), new(15, [3])));
        var id = match.State.Trades!.Single().Id;
        Assert.AreEqual("trade_recipient_only", match.ResolveTrade(0, id, true));
        Assert.AreEqual("trade_not_found", match.ResolveTrade(2, id, true));
        Assert.IsNull(match.ResolveTrade(1, id, true));
        Assert.AreEqual(1455, match.State.Players[0].Balance);
        Assert.AreEqual(1545, match.State.Players[1].Balance);
        CollectionAssert.AreEqual(new[] { new PropertyOwner(2, 1), new PropertyOwner(3, 0) }, match.State.Properties);
        Assert.AreEqual("trade_not_found", match.ResolveTrade(1, id, true));
    }

    [TestMethod]
    public void StaleProposalWithSoldPropertyCannotTransferEitherSide()
    {
        var match = TradingMatch();
        Assert.IsNull(match.ProposeTrade(0, 1, new(20, [2]), new(30, [3])));
        var staleId = match.State.Trades!.Single().Id;
        Assert.IsNull(match.ProposeTrade(2, 0, new(70, []), new(0, [2])));
        var current = match.State.Trades!.Single(trade => trade.FromSeat == 2);
        Assert.IsNull(match.ResolveTrade(0, current.Id, true));
        var balances = match.State.Players.Select(player => player.Balance).ToArray();
        var ownership = match.State.Properties.ToArray();

        Assert.AreEqual("trade_property_changed", match.ResolveTrade(1, staleId, true));
        CollectionAssert.AreEqual(balances, match.State.Players.Select(player => player.Balance).ToArray());
        CollectionAssert.AreEqual(ownership, match.State.Properties);
        Assert.IsNull(match.ResolveTrade(1, staleId, false));
    }

    [TestMethod]
    public void AcceptanceRechecksAvailableCash()
    {
        var match = TradingMatch();
        Assert.IsNull(match.ProposeTrade(1, 0, new(50, []), new(0, [2])));
        match.State.Players[1] = match.State.Players[1] with { Balance = 49 };

        Assert.AreEqual("insufficient_funds", match.ResolveTrade(0, match.State.Trades!.Single().Id, true));
        Assert.AreEqual(1500, match.State.Players[0].Balance);
        Assert.AreEqual(new PropertyOwner(2, 0), match.State.Properties[0]);
    }

    [TestMethod]
    public void RoomSnapshotsOnlyExposeTradesToParticipantsAndEnforceRevision()
    {
        var room = new Room("TESTROOM", 1, "free", "city", "park", "compact", Options,
            new MatchConfiguration("compact", 32, MatchConfiguration.ClassicVersion), TradingMatch().State, 3,
            [new(1, "One", 0, true, true), new(2, "Two", 1, true, true), new(3, "Three", 2, true, true)]);
        var boards = new BoardRulesCatalog();

        Assert.IsNull(room.ProposeTrade(1, 3, boards, 1, new(0, [2]), new(60, [])));
        Assert.HasCount(1, room.Snapshot(1).Game!.Trades);
        Assert.HasCount(1, room.Snapshot(2).Game!.Trades);
        Assert.IsEmpty(room.Snapshot(3).Game!.Trades);
        Assert.AreEqual("match_changed", room.ResolveTrade(2, 3, boards, UnexpectedChoice, 1, true));
        Assert.IsNull(room.ResolveTrade(2, 4, boards, UnexpectedChoice, 1, true));
        Assert.IsEmpty(room.Snapshot(2).Game!.Trades);
        Assert.AreEqual(1, room.Snapshot(3).Game!.Properties[0].Seat);
    }

    [TestMethod]
    public void ParkHasNoAction()
    {
        var match = Landing("park", UnexpectedChoice);
        Assert.IsNull(match.Act(0, MatchAction.Roll, RollThree));
        Assert.AreEqual(0, match.State.Players[0].Position);
        Assert.AreEqual(1500, match.State.Players[0].Balance);
        Assert.AreEqual(MatchPhase.End, match.State.Phase);
    }

    [TestMethod]
    public void SkippingRouletteDoesNotUseRandomnessOrLoseBonusRoll()
    {
        var match = Landing("roulette", UnexpectedChoice, start: 14);
        Assert.IsNull(match.Act(0, MatchAction.Roll, () => new(1, 1)));
        Assert.AreEqual(MatchPhase.Roulette, match.State.Phase);
        Assert.AreEqual("not_your_turn", match.Act(1, MatchAction.RoulettePlay, RollThree));
        Assert.IsNull(match.Act(0, MatchAction.RoulettePass, RollThree));
        Assert.AreEqual(1500, match.State.Players[0].Balance);
        Assert.AreEqual(MatchPhase.Roll, match.State.Phase);
    }

    [TestMethod]
    [DataRow(0, 1575)]
    [DataRow(1, 1425)]
    public void RouletteResultUsesTheConfiguredStake(int outcome, int balance)
    {
        var match = Landing("roulette", upper => { Assert.AreEqual(2, upper); return outcome; });
        Assert.IsNull(match.Act(0, MatchAction.Roll, RollThree));
        Assert.IsNull(match.Act(0, MatchAction.RoulettePlay, RollThree));
        Assert.AreEqual(balance, match.State.Players[0].Balance);
        Assert.AreEqual(MatchPhase.End, match.State.Phase);
    }

    [TestMethod]
    public void JackpotPaysAndClearsOnlyCollectedFees()
    {
        var match = Landing("jackpot", UnexpectedChoice, start: 1);
        match.State.Players[0] = match.State.Players[0] with { Balance = 15 };
        match.State.Players[1] = match.State.Players[1] with { Position = 13 };
        Assert.IsNull(match.Act(0, MatchAction.Roll, RollThree));
        Assert.AreEqual(15, match.State.Jackpot);
        var debt = match.State.Debts!.Single();
        Assert.AreEqual(27, debt.Amount);
        Assert.AreEqual(MatchDebtPurpose.BoardFee, debt.Purpose);
        Assert.IsFalse(debt.IsJailFee);

        Assert.IsNull(match.Act(0, MatchAction.End, RollThree));
        Assert.IsNull(match.Act(1, MatchAction.Roll, RollThree));
        Assert.AreEqual(1515, match.State.Players[1].Balance);
        Assert.AreEqual(0, match.State.Jackpot);
    }

    [TestMethod]
    public void TeleportAlwaysExcludesOriginAndAppliesLandingRent()
    {
        var match = Landing("teleport", count => { Assert.AreEqual(Board.Length - 1, count); return 2; },
            properties: [new(3, 1)]);
        Assert.IsNull(match.Act(0, MatchAction.Roll, RollThree));
        Assert.AreEqual(3, match.State.Players[0].Position);
        Assert.AreEqual(1475, match.State.Players[0].Balance);
        Assert.AreEqual(1525, match.State.Players[1].Balance);
        CollectionAssert.AreEqual(new[] { "dice", "roll", "teleport", "rent" },
            match.State.RecentEvents!.Select(entry => entry.Kind).ToArray());
        Assert.AreEqual("rent", match.State.LastEvent!.Kind);
    }

    [TestMethod]
    public void TeleportToJailTileSendsThePlayerToJail()
    {
        var match = Landing("teleport", _ => 11);
        Assert.IsNull(match.Act(0, MatchAction.Roll, RollThree));
        Assert.IsTrue(match.State.Players[0].Jailed);
        Assert.AreEqual(8, match.State.Players[0].Position);
        Assert.AreEqual(1, match.State.TurnIndex);
    }

    private static ClassicMatch TradingMatch(bool allies = false)
    {
        var state = ClassicMatch.Create([new(0, 0), new(1, allies ? 0 : 1), new(2, 2)], Options);
        return new ClassicMatch(Board, Options, state with { Properties = [new(2, 0), new(3, 1)] });
    }

    private static ClassicMatch Landing(string corner, Func<int, int> choose, int start = 13, PropertyOwner[]? properties = null)
    {
        var state = ClassicMatch.Create([new(0, 0), new(1, 1)], Options);
        state.Players[0] = state.Players[0] with { Position = start };
        return new ClassicMatch(Board, Options, state with { Properties = properties ?? [] }, corner, choose);
    }

    private static DiceRoll RollThree() => new(1, 2);
    private static int UnexpectedChoice(int _) => throw new AssertFailedException("This action must not choose a random result.");
}
