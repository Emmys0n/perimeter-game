using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Perimeter.Server.Matches;
using Perimeter.Server.Rooms;

namespace Perimeter.Server.Tests;

[TestClass]
public sealed class ConfirmedEventsTests
{
    private static readonly BoardRulesCatalog Catalog = new();
    private static readonly IReadOnlyList<TileRule> Board = Catalog.Get(MatchConfiguration.Perimeter);
    private static readonly IReadOnlyList<ChanceCard> Cards = Catalog.GetEvents(MatchConfiguration.Perimeter);
    private static readonly MatchOptions Options = MatchOptions.MarketDefault;

    [TestMethod]
    public void TheMarketHasTheTenSpecifiedCards()
    {
        CollectionAssert.AreEquivalent(new[] { "found-money", "birthday", "lost-money", "insurance", "repairs",
            "teleport", "jail", "sleep", "reverse", "beauty-contest" }, Cards.Select(card => card.Id).ToArray());
    }

    [TestMethod]
    [DataRow("found-money", 0, 500)]
    [DataRow("found-money", 1, 1000)]
    [DataRow("beauty-contest", null, 1000)]
    public void CreditIsSelectedOnceAndClaimedAfterReload(string card, int? choice, int amount)
    {
        var match = Draw(card, choice);
        Assert.AreEqual(MatchPhase.Event, match.State.Phase);
        Assert.AreEqual(16000, match.State.Players[0].Balance);
        Assert.AreEqual(amount, match.State.PendingEvent!.Amount);

        var resumed = Create(JsonSerializer.Deserialize<MatchState>(JsonSerializer.Serialize(match.State))!);
        Assert.AreEqual("not_your_turn", resumed.Act(1, MatchAction.ConfirmEvent, NoRoll));
        Assert.AreEqual("invalid_match_action", resumed.Act(0, MatchAction.End, NoRoll));
        Assert.IsNull(resumed.Act(0, MatchAction.ConfirmEvent, NoRoll));
        Assert.AreEqual(16000 + amount, resumed.State.Players[0].Balance);
        Assert.AreEqual("chance_credit", resumed.State.LastEvent!.Kind);
        Assert.AreEqual("invalid_match_action", resumed.Act(0, MatchAction.ConfirmEvent, NoRoll));
    }

    [TestMethod]
    [DataRow("lost-money", 0, 1000)]
    [DataRow("lost-money", 1, 2000)]
    [DataRow("insurance", null, 1500)]
    public void NegativeCardsShowTheExactChargeAndWaitForPayment(string card, int? choice, int amount)
    {
        var match = Draw(card, choice);
        Assert.AreEqual(MatchPhase.Payment, match.State.Phase);
        Assert.AreEqual(Cards.Single(item => item.Id == card).Title, match.State.PaymentDue!.Title);
        Assert.AreEqual(amount, match.State.PaymentDue.Amount);
        Assert.AreEqual(16000, match.State.Players[0].Balance);
        Assert.AreEqual("invalid_match_action", match.Act(0, MatchAction.ConfirmEvent, NoRoll));
        Assert.IsNull(match.Act(0, MatchAction.Pay, NoRoll));
        Assert.AreEqual(16000 - amount, match.State.Players[0].Balance);
    }

    [TestMethod]
    public void BirthdayWaitsForEachOpponentAndPreservesTheTurnAndBalancesUntilConfirmation()
    {
        var state = ClassicMatch.Create([new(0, 0), new(1, 0), new(2, 1), new(3, 2), new(4, 3)], Options);
        state.Players[0] = state.Players[0] with { Position = 4 };
        state.Players[3] = state.Players[3] with { Balance = 200 };
        state.Players[4] = state.Players[4] with { Eliminated = true };
        var match = Draw("birthday", state: state with { Properties = [new(1, 3)] });
        Assert.AreEqual(500, match.State.PendingEvent!.Amount);
        Assert.IsNull(match.Act(0, MatchAction.ConfirmEvent, NoRoll));
        Assert.AreEqual(MatchPhase.Payment, match.State.Phase);
        Assert.AreEqual(0, match.State.TurnIndex);
        Assert.AreEqual(2, match.State.ActionSeat);
        Assert.AreEqual("not_your_turn", match.Act(0, MatchAction.End, NoRoll));
        Assert.AreEqual("not_your_turn", match.Act(3, MatchAction.Pay, NoRoll));
        CollectionAssert.AreEqual(new[] { 16000, 16000, 16000, 200, 16000 }, Balances(match));
        Assert.IsNull(match.Act(2, MatchAction.Pay, NoRoll));

        var resumed = Create(JsonSerializer.Deserialize<MatchState>(JsonSerializer.Serialize(match.State))!);
        Assert.AreEqual(3, resumed.State.ActionSeat);
        Assert.AreEqual(500, resumed.State.PaymentDue!.Amount);
        Assert.AreEqual("not_your_turn", resumed.Act(2, MatchAction.Pay, NoRoll));
        Assert.AreEqual("insufficient_funds", resumed.Act(3, MatchAction.Pay, NoRoll));
        CollectionAssert.AreEqual(new[] { 16500, 16000, 15500, 200, 16000 }, Balances(resumed));
        Assert.IsNull(resumed.Act(3, MatchAction.Mortgage, NoRoll, 1));
        Assert.AreEqual(500, resumed.State.Players[3].Balance);
        Assert.AreEqual(16500, resumed.State.Players[0].Balance);
        Assert.IsNull(resumed.Act(3, MatchAction.Pay, NoRoll));
        CollectionAssert.AreEqual(new[] { 17000, 16000, 15500, 0, 16000 }, Balances(resumed));
        Assert.AreEqual(MatchPhase.End, resumed.State.Phase);
        Assert.AreEqual(0, resumed.State.ActionSeat);
    }

    [TestMethod]
    public void GivingUpRemovesThePlayersUnpaidGiftsAndKeepsTheQueueUsable()
    {
        var match = Draw("birthday");
        Assert.IsNull(match.Act(0, MatchAction.ConfirmEvent, NoRoll));
        Assert.IsNull(match.Act(1, MatchAction.Forfeit, NoRoll));
        Assert.AreEqual(2, match.State.ActionSeat);
        Assert.AreEqual(16000, match.State.Players[0].Balance);
        Assert.IsNull(match.Act(2, MatchAction.Pay, NoRoll));
        Assert.AreEqual(16500, match.State.Players[0].Balance);
        Assert.AreEqual(MatchPhase.End, match.State.Phase);
    }

    [TestMethod]
    public void BirthdayRecipientForfeitCancelsEveryUnpaidGift()
    {
        var match = Draw("birthday");
        Assert.IsNull(match.Act(0, MatchAction.ConfirmEvent, NoRoll));
        Assert.IsNull(match.Act(0, MatchAction.Forfeit, NoRoll));
        Assert.IsNull(match.State.PaymentDue);
        Assert.AreEqual(MatchPhase.Start, match.State.Phase);
        Assert.AreEqual(1, match.State.ActionSeat);
        CollectionAssert.AreEqual(new[] { 0, 16000, 16000 }, Balances(match));
    }

    [TestMethod]
    public void RepairsUseOwnedLevelsAndRequireTheFullAmount()
    {
        var state = Initial() with
        {
            Properties = [new(1, 0, Level: 1), new(3, 0, Level: 4), new(37, 0, Level: 5), new(39, 1, Level: 5)]
        };
        state.Players[0] = state.Players[0] with { Balance = 2600 };
        var match = Draw("repairs", state: state);
        Assert.AreEqual(2750, match.State.PaymentDue!.Amount);
        Assert.AreEqual("insufficient_funds", match.Act(0, MatchAction.Pay, NoRoll));
        Assert.AreEqual(2600, match.State.Players[0].Balance);
        Assert.IsNull(match.Act(0, MatchAction.Mortgage, NoRoll, 1));
        Assert.IsNull(match.Act(0, MatchAction.Pay, NoRoll));
        Assert.AreEqual(150, match.State.Players[0].Balance);
        Assert.AreEqual("chance_fee_paid", match.State.LastEvent!.Kind);
    }

    [TestMethod]
    public void RepairsWithoutBranchesStillRequireAcknowledgement()
    {
        var match = Draw("repairs");
        Assert.AreEqual("repair_free", match.State.PendingEvent!.Kind);
        Assert.IsNull(match.Act(0, MatchAction.ConfirmEvent, NoRoll));
        Assert.AreEqual(16000, match.State.Players[0].Balance);
    }

    [TestMethod]
    [DataRow(17, false)]
    [DataRow(35, true)]
    public void TeleportAppliesTheDestinationButOnlyDrawsOneChanceCard(int destination, bool offersProperty)
    {
        var match = Draw("teleport", destination - 1);
        Assert.AreEqual(7, match.State.Players[0].Position);
        Assert.AreEqual(destination, match.State.PendingEvent!.Destination);
        Assert.IsNull(match.Act(0, MatchAction.ConfirmEvent, NoRoll));
        Assert.AreEqual(destination, match.State.Players[0].Position);
        Assert.AreEqual(offersProperty ? MatchPhase.Offer : MatchPhase.End, match.State.Phase);
        Assert.HasCount(1, match.State.RecentEvents!.Where(entry => entry.Kind == "chance_landing").ToArray());
    }

    [TestMethod]
    public void ReverseUsesTheLastDiceAndDoesNotAwardAnotherLap()
    {
        var state = Initial(39);
        var match = Draw("reverse", state: state);
        Assert.AreEqual(2, match.State.Players[0].Position);
        Assert.AreEqual(18000, match.State.Players[0].Balance);
        Assert.AreEqual(-3, match.State.PendingEvent!.Steps);
        Assert.IsNull(match.Act(0, MatchAction.ConfirmEvent, NoRoll));
        Assert.AreEqual(39, match.State.Players[0].Position);
        Assert.AreEqual(18000, match.State.Players[0].Balance);
        Assert.AreEqual(MatchPhase.Offer, match.State.Phase);
        Assert.AreEqual(-3, match.State.LastEvent!.Steps);
    }

    [TestMethod]
    public void JailCardMovesOnConfirmationAndWaitsForTheEndOfTheTurn()
    {
        var match = Draw("jail");
        Assert.AreEqual(7, match.State.Players[0].Position);
        Assert.IsFalse(match.State.Players[0].Jailed);
        Assert.IsNull(match.Act(0, MatchAction.ConfirmEvent, NoRoll));
        Assert.AreEqual(10, match.State.Players[0].Position);
        Assert.IsTrue(match.State.Players[0].Jailed);
        Assert.AreEqual(0, match.State.TurnIndex);
        Assert.AreEqual(MatchPhase.End, match.State.Phase);
        Assert.IsNull(match.Act(0, MatchAction.End, NoRoll));
        Assert.AreEqual(1, match.State.TurnIndex);
        Assert.AreEqual(MatchPhase.Start, match.State.Phase);
    }

    [TestMethod]
    public void SleepSkipsExactlyTheNextScheduledTurn()
    {
        var state = Initial();
        state.Players[1] = state.Players[1] with { Position = 37 };
        state.Players[2] = state.Players[2] with { Position = 37 };
        var match = Draw("sleep", state: state);
        Assert.AreEqual(0, match.State.Players[0].TurnsToSkip);
        Assert.IsNull(match.Act(0, MatchAction.ConfirmEvent, NoRoll));
        Assert.AreEqual(1, match.State.Players[0].TurnsToSkip);
        Assert.IsNull(match.Act(0, MatchAction.End, NoRoll));

        for (var seat = 1; seat <= 2; seat++)
        {
            Assert.IsNull(match.Act(seat, MatchAction.Start, NoRoll));
            Assert.IsNull(match.Act(seat, MatchAction.Roll, Three));
            Assert.IsNull(match.Act(seat, MatchAction.End, NoRoll));
        }
        Assert.AreEqual(2, match.State.Round);
        Assert.AreEqual(1, match.State.TurnIndex);
        Assert.AreEqual(0, match.State.Players[0].TurnsToSkip);
        Assert.AreEqual("turn_skipped", match.State.LastEvent!.Kind);
        Assert.AreEqual(0, match.State.LastEvent.Seat);
    }

    [TestMethod]
    public void PatrolAndCornerPaymentsAreConfirmed()
    {
        var patrol = Create(Initial(27));
        Assert.IsNull(patrol.Act(0, MatchAction.Roll, Three));
        Assert.AreEqual(30, patrol.State.Players[0].Position);
        Assert.IsNull(patrol.Act(0, MatchAction.ConfirmEvent, NoRoll));
        Assert.IsTrue(patrol.State.Players[0].Jailed);

        var jackpot = Create(Initial(17) with { Jackpot = 1200 }, corner: "jackpot");
        Assert.IsNull(jackpot.Act(0, MatchAction.Roll, Three));
        Assert.AreEqual(16000, jackpot.State.Players[0].Balance);
        Assert.AreEqual(1200, jackpot.State.Jackpot);
        Assert.IsNull(jackpot.Act(0, MatchAction.ConfirmEvent, NoRoll));
        Assert.AreEqual(17200, jackpot.State.Players[0].Balance);
        Assert.AreEqual(0, jackpot.State.Jackpot);

        var roulette = Create(Initial(17), [0], "roulette");
        Assert.IsNull(roulette.Act(0, MatchAction.Roll, Three));
        Assert.IsNull(roulette.Act(0, MatchAction.RoulettePlay, NoRoll));
        Assert.AreEqual(16000, roulette.State.Players[0].Balance);
        Assert.IsNull(roulette.Act(0, MatchAction.ConfirmEvent, NoRoll));
        Assert.AreEqual(16000 + Options.RouletteStake, roulette.State.Players[0].Balance);
    }

    private static ClassicMatch Draw(string card, int? choice = null, MatchState? state = null)
    {
        var index = Cards.ToList().FindIndex(item => item.Id == card);
        Assert.IsGreaterThanOrEqualTo(0, index);
        var match = Create(state ?? Initial(), choice is { } value ? [index, value] : [index]);
        Assert.IsNull(match.Act(0, MatchAction.Roll, Three));
        return match;
    }

    private static MatchState Initial(int position = 4)
    {
        var state = ClassicMatch.Create([new(0, 0), new(1, 1), new(2, 2)], Options);
        state.Players[0] = state.Players[0] with { Position = position };
        return state;
    }

    private static ClassicMatch Create(MatchState state, int[]? outcomes = null, string corner = "park")
    {
        var queued = new Queue<int>(outcomes ?? []);
        return new ClassicMatch(Board, Options, state, corner, limit =>
        {
            Assert.IsTrue(queued.TryDequeue(out var value), "Unexpected second random outcome.");
            Assert.IsTrue(value >= 0 && value < limit);
            return value;
        }, Cards, marketRules: true);
    }

    private static int[] Balances(ClassicMatch match) => match.State.Players.Select(player => player.Balance).ToArray();
    private static DiceRoll Three() => new(1, 2);
    private static DiceRoll NoRoll() => throw new AssertFailedException("Confirmation cannot roll dice.");
}
