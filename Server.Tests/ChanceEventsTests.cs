using Microsoft.VisualStudio.TestTools.UnitTesting;
using Perimeter.Server.Matches;
using Perimeter.Server.Rooms;

namespace Perimeter.Server.Tests;

[TestClass]
public sealed class ChanceEventsTests
{
    private static readonly BoardRulesCatalog Catalog = new();
    private static readonly MatchConfiguration SplitCorner = new("perimeter", 41, MatchConfiguration.PerimeterSplitVersion);
    private static readonly IReadOnlyList<TileRule> Board = Catalog.Get(SplitCorner);
    private static readonly IReadOnlyList<ChanceCard> Cards = Catalog.GetEvents(SplitCorner);

    [TestMethod]
    public void NewRoomsSwapTheModuleAndEventWhileSavedRoomsKeepTheirRoute()
    {
        var legacy = new MatchConfiguration("perimeter", 40, MatchConfiguration.PerimeterLegacyVersion);
        Assert.AreEqual("chance-near-start", Board[37].Id);
        Assert.AreEqual("module", Board[38].Id);
        Assert.AreEqual("module", Catalog.Get(legacy)[36].Id);
        Assert.AreEqual("chance-near-start", Catalog.Get(legacy)[37].Id);
        Assert.HasCount(0, Catalog.GetEvents(legacy));
    }

    [TestMethod]
    [DataRow("grant", "chance_credit", 100, 1600)]
    [DataRow("repairs", "chance_fee", 75, 1425)]
    public void BankEventsRecordTheCardAndChangeTheBalance(string card, string kind, int amount, int balance)
    {
        var match = Create(4, card);

        Assert.IsNull(match.Act(0, MatchAction.Roll, Three));
        Assert.AreEqual(balance, match.State.Players[0].Balance);
        Assert.AreEqual(MatchPhase.End, match.State.Phase);
        Assert.AreEqual(new MatchEvent(kind, 0, 7, amount, Cards.Single(item => item.Id == card).Title), match.State.LastEvent);
        Assert.AreEqual(new MatchEvent("chance_landing", 0, 7, 0), match.State.RecentEvents![^2]);
    }

    [TestMethod]
    public void AnUnpaidFeeUsesTheExistingDebtDeadline()
    {
        var match = Create(4, "repairs", balance: 10);

        Assert.IsNull(match.Act(0, MatchAction.Roll, Three));
        Assert.AreEqual(0, match.State.Players[0].Balance);
        var debt = match.State.Debts!.Single();
        Assert.IsNull(debt.CreditorSeat);
        Assert.AreEqual(65, debt.Amount);
        Assert.AreEqual(match.State.Round + MatchOptions.Default.DebtGraceRounds, debt.DueRound);
        Assert.AreEqual(MatchDebtPurpose.ChanceFee, debt.Purpose);
    }

    [TestMethod]
    [DataRow(40, "express", 5, 1700, true)]
    [DataRow(40, "detour", 0, 1700, false)]
    [DataRow(4, "return", 0, 1700, false)]
    [DataRow(31, "express", 37, 1500, false)]
    public void MovementResolvesTheDestinationWithoutDrawingAnotherCard(int start, string card, int destination, int balance, bool offersProperty)
    {
        var match = Create(start, card);

        Assert.IsNull(match.Act(0, MatchAction.Roll, Three));
        Assert.AreEqual(destination, match.State.Players[0].Position);
        Assert.AreEqual(balance, match.State.Players[0].Balance);
        Assert.AreEqual(offersProperty ? MatchPhase.Offer : MatchPhase.End, match.State.Phase);
        Assert.AreEqual("chance_move", match.State.LastEvent!.Kind);
    }

    [TestMethod]
    public void PatrolDetainsThePlayerAndEndsTheirTurn()
    {
        var match = Create(4, "patrol");

        Assert.IsNull(match.Act(0, MatchAction.Roll, Three));
        Assert.AreEqual(10, match.State.Players[0].Position);
        Assert.IsTrue(match.State.Players[0].Jailed);
        Assert.AreEqual(1, match.State.TurnIndex);
        Assert.AreEqual("chance_jail", match.State.LastEvent!.Kind);
    }

    [TestMethod]
    public void GiftsTransferAvailableCashFromActiveOpponentsOnly()
    {
        var match = Create(4, "birthday");

        Assert.IsNull(match.Act(0, MatchAction.Roll, Three));
        CollectionAssert.AreEqual(new[] { 1535, 1500, 0, 1475, 0 }, match.State.Players.Select(player => player.Balance).ToArray());
        Assert.AreEqual(35, match.State.LastEvent!.Amount);
    }

    [TestMethod]
    public void PaymentsCanLeaveDebtToEachOpponent()
    {
        var match = Create(4, "promotion", balance: 10);

        Assert.IsNull(match.Act(0, MatchAction.Roll, Three));
        CollectionAssert.AreEqual(new[] { 0, 1500, 20, 1500, 0 }, match.State.Players.Select(player => player.Balance).ToArray());
        CollectionAssert.AreEqual(new[] { (2, 10), (3, 20) },
            match.State.Debts!.Select(debt => (debt.CreditorSeat!.Value, debt.Amount)).ToArray());
        Assert.AreEqual("chance_pay", match.State.LastEvent!.Kind);
    }

    private static ClassicMatch Create(int position, string card, int balance = 1500)
    {
        var state = ClassicMatch.Create([new(0, 0), new(1, 0), new(2, 1), new(3, 1), new(4, 2)], MatchOptions.Default);
        state.Players[0] = state.Players[0] with { Position = position, Balance = balance };
        state.Players[2] = state.Players[2] with { Balance = 10 };
        state.Players[4] = state.Players[4] with { Balance = 0, Eliminated = true };
        var outcome = Cards.ToList().FindIndex(item => item.Id == card);
        Assert.IsGreaterThanOrEqualTo(0, outcome);
        var drawn = false;
        return new ClassicMatch(Board, MatchOptions.Default, state, "park", upperBound =>
        {
            Assert.IsFalse(drawn);
            Assert.AreEqual(Cards.Count, upperBound);
            drawn = true;
            return outcome;
        }, Cards);
    }

    private static DiceRoll Three() => new(1, 2);
}
