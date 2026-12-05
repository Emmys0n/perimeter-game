using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Perimeter.Server.Accounts;
using Perimeter.Server.Matches;
using Perimeter.Server.Rooms;

namespace Perimeter.Server.Tests;

[TestClass]
public sealed class MarketRulesTests
{
    private static readonly BoardRulesCatalog Catalog = new();
    private static readonly IReadOnlyList<TileRule> Board = Catalog.Get(MatchConfiguration.Perimeter);
    private static readonly MatchOptions Options = MatchOptions.MarketDefault;

    [TestMethod]
    public void NewRoomsStartAtSixteenThousandWithTheNewRoute()
    {
        var room = Room.Create("TESTROOM", new CurrentAccount(1, "Host"));
        Assert.AreEqual(16000, room.Settings.Economy.StartingCash);
        Assert.AreEqual(2000, room.Settings.Economy.LapBonus);
        Assert.AreEqual("market-chanel", Board[1].Id);
        Assert.AreEqual(600, Board[1].Price);
        Assert.AreEqual("market-vk", Board[11].Id);
        Assert.AreEqual("market-nokia", Board[39].Id);
        Assert.HasCount(40, Board);
    }

    [TestMethod]
    public void ThirdFailedRollWaitsForAnExplicitPaymentThenOneRoll()
    {
        var match = Prisoner();
        Assert.IsNull(match.Act(0, MatchAction.Roll, Three));
        Assert.AreEqual(MatchPhase.JailPayment, match.State.Phase);
        Assert.AreEqual(16000, match.State.Players[0].Balance);
        Assert.IsTrue(match.State.Players[0].Jailed);
        Assert.IsNull(match.State.Debts);
        Assert.AreEqual("invalid_match_action", match.Act(0, MatchAction.End, UnexpectedRoll));

        Assert.IsNull(match.Act(0, MatchAction.JailPay, UnexpectedRoll));
        Assert.AreEqual(15500, match.State.Players[0].Balance);
        Assert.AreEqual(10, match.State.Players[0].Position);
        Assert.IsTrue(match.State.AfterJailMove);
        Assert.IsFalse(match.State.Players[0].Jailed);
        Assert.AreEqual(1, match.State.RollNumber);

        Assert.IsNull(match.Act(0, MatchAction.Roll, () => new DiceRoll(1, 1)));
        Assert.AreEqual(12, match.State.Players[0].Position);
        Assert.AreEqual(MatchPhase.Offer, match.State.Phase);
        Assert.IsFalse(match.State.RepeatRoll);
        Assert.IsFalse(match.State.AfterJailMove);
    }

    [TestMethod]
    public void ADoubleInJailAlsoGrantsOneFreshRoll()
    {
        var match = Prisoner();
        Assert.IsNull(match.Act(0, MatchAction.Roll, () => new DiceRoll(2, 2)));
        Assert.AreEqual(16000, match.State.Players[0].Balance);
        Assert.AreEqual(10, match.State.Players[0].Position);
        Assert.IsTrue(match.State.AfterJailMove);
        Assert.AreEqual(MatchPhase.Roll, match.State.Phase);
    }

    [TestMethod]
    public void VoluntaryBuyoutAlsoGrantsOneFreshRoll()
    {
        var match = Prisoner();
        Assert.IsNull(match.Act(0, MatchAction.JailBuyout, UnexpectedRoll));
        Assert.AreEqual(15500, match.State.Players[0].Balance);
        Assert.AreEqual(10, match.State.Players[0].Position);
        Assert.IsTrue(match.State.AfterJailMove);
        Assert.AreEqual(0, match.State.RollNumber);
    }

    [TestMethod]
    public void PaymentWithInsufficientCashCreatesDebtAfterTheClickAndCanBeSettled()
    {
        var match = Prisoner(300, [new PropertyOwner(1, 0)]);
        Assert.IsNull(match.Act(0, MatchAction.Roll, Three));
        Assert.AreEqual(300, match.State.Players[0].Balance);
        Assert.IsNull(match.State.Debts);

        Assert.IsNull(match.Act(0, MatchAction.JailPay, UnexpectedRoll));
        Assert.AreEqual(0, match.State.Players[0].Balance);
        Assert.AreEqual(200, match.State.Debts!.Single().Amount);
        Assert.IsTrue(match.State.Players[0].Jailed);
        Assert.IsNull(match.Act(0, MatchAction.Mortgage, UnexpectedRoll, 1));
        Assert.AreEqual(100, match.State.Players[0].Balance);
        Assert.IsFalse(match.State.Players[0].Jailed);
        Assert.IsTrue(match.State.AfterJailMove);
    }

    [TestMethod]
    public void AuctionRaisesBidsByOneHundredAndChargesOnlyTheWinner()
    {
        var match = WithOffer();
        Assert.IsNull(match.Act(0, MatchAction.End, UnexpectedRoll));
        Assert.AreEqual(MatchPhase.Auction, match.State.Phase);
        Assert.AreEqual(700, match.State.Auction!.NextBid);
        Assert.AreEqual(1, match.State.Auction.BidderSeat);
        CollectionAssert.AreEqual(new[] { 0 }, match.State.Auction.PassedSeats);
        Assert.AreEqual("not_auction_bidder", match.Act(0, MatchAction.AuctionBid, UnexpectedRoll));
        Assert.IsNull(match.Act(1, MatchAction.AuctionBid, UnexpectedRoll));

        var matchState = JsonSerializer.Deserialize<MatchState>(JsonSerializer.Serialize(match.State))!;
        var resumed = Create(matchState);
        Assert.AreEqual(800, resumed.State.Auction!.NextBid);
        Assert.AreEqual(16000, resumed.State.Players[1].Balance);
        Assert.IsNull(resumed.Act(2, MatchAction.AuctionBid, UnexpectedRoll));
        Assert.AreEqual(900, resumed.State.Auction!.NextBid);
        Assert.AreEqual(1, resumed.State.Auction.BidderSeat);
        Assert.AreEqual("not_auction_bidder", resumed.Act(0, MatchAction.AuctionBid, UnexpectedRoll));
        Assert.IsNull(resumed.Act(1, MatchAction.AuctionPass, UnexpectedRoll));

        Assert.IsNull(resumed.State.Auction);
        Assert.AreEqual(new PropertyOwner(1, 2), resumed.State.Properties.Single());
        Assert.AreEqual(15200, resumed.State.Players[2].Balance);
        Assert.AreEqual(16000, resumed.State.Players[1].Balance);
        Assert.AreEqual(1, resumed.State.TurnIndex);
    }

    [TestMethod]
    public void AuctionWithoutBidsLeavesThePropertyFree()
    {
        var match = WithOffer();
        Assert.IsNull(match.Act(0, MatchAction.End, UnexpectedRoll));
        Assert.IsNull(match.Act(1, MatchAction.AuctionPass, UnexpectedRoll));
        Assert.AreEqual(2, match.State.Auction!.BidderSeat);
        Assert.AreEqual(700, match.State.Auction.NextBid);
        Assert.IsNull(match.Act(2, MatchAction.AuctionPass, UnexpectedRoll));
        Assert.HasCount(0, match.State.Properties);
        Assert.IsNull(match.State.Auction);
        Assert.AreEqual(1, match.State.TurnIndex);
    }

    [TestMethod]
    [DataRow(1, 250)]
    [DataRow(2, 500)]
    [DataRow(3, 1000)]
    [DataRow(4, 2000)]
    public void CarRentDependsOnNumberOwnedAndRequiresConfirmation(int count, int rent)
    {
        var cars = new[] { 5, 15, 25, 35 }.Take(count).Select(position => new PropertyOwner(position, 1)).ToArray();
        var match = At(2, cars);
        Assert.IsNull(match.Act(0, MatchAction.Roll, Three));
        Assert.AreEqual(MatchPhase.RentPayment, match.State.Phase);
        Assert.AreEqual(new MatchRentPayment(1, rent), match.State.PendingRent);
        Assert.AreEqual(16000, match.State.Players[0].Balance);
        Assert.AreEqual(16000, match.State.Players[1].Balance);
        Assert.IsNull(match.Act(0, MatchAction.RentPay, UnexpectedRoll));
        Assert.AreEqual(16000 - rent, match.State.Players[0].Balance);
        Assert.AreEqual(16000 + rent, match.State.Players[1].Balance);
    }

    [TestMethod]
    [DataRow(1, 450)]
    [DataRow(2, 900)]
    public void GameCompanyRentMultipliesTheActualDiceSum(int count, int rent)
    {
        var games = new[] { 12, 28 }.Take(count).Select(position => new PropertyOwner(position, 1)).ToArray();
        var match = At(9, games);
        Assert.IsNull(match.Act(0, MatchAction.Roll, Three));
        Assert.AreEqual(rent, match.State.PendingRent!.Amount);
        Assert.AreEqual(16000, match.State.Players[0].Balance);
        Assert.AreEqual(new RentQuote(150 * count, true), RentQuote.For(Board, games[0], games));
    }

    [TestMethod]
    public void RentPromptSurvivesReloadAndPaymentKeepsTheEarnedDouble()
    {
        var match = At(1, [new PropertyOwner(3, 1)]);
        Assert.IsNull(match.Act(0, MatchAction.Roll, () => new DiceRoll(1, 1)));
        var resumed = Create(JsonSerializer.Deserialize<MatchState>(JsonSerializer.Serialize(match.State))!);
        var rent = Board[3].Rent;
        Assert.AreEqual(new MatchRentPayment(1, rent), resumed.State.PendingRent);
        Assert.AreEqual("invalid_match_action", resumed.Act(0, MatchAction.End, UnexpectedRoll));
        Assert.AreEqual("invalid_match_action", resumed.Act(0, MatchAction.Roll, UnexpectedRoll));
        Assert.AreEqual("not_your_turn", resumed.Act(1, MatchAction.RentPay, UnexpectedRoll));
        Assert.IsNull(resumed.Act(0, MatchAction.RentPay, UnexpectedRoll));
        Assert.AreEqual(MatchPhase.Roll, resumed.State.Phase);
        Assert.IsNull(resumed.State.PendingRent);
        Assert.AreEqual("invalid_match_action", resumed.Act(0, MatchAction.RentPay, UnexpectedRoll));
        Assert.AreEqual(16000 - rent, resumed.State.Players[0].Balance);
    }

    [TestMethod]
    public void InsufficientFundsBecomeRentDebtOnlyOnConfirmation()
    {
        var state = Initial();
        state.Players[0] = state.Players[0] with { Balance = 100, Position = 2 };
        var match = Create(state with { Properties = [new PropertyOwner(5, 1)] });
        Assert.IsNull(match.Act(0, MatchAction.Roll, Three));
        Assert.IsNull(match.State.Debts);
        Assert.AreEqual(100, match.State.Players[0].Balance);
        Assert.IsNull(match.Act(0, MatchAction.RentPay, UnexpectedRoll));
        Assert.AreEqual(MatchPhase.End, match.State.Phase);
        Assert.AreEqual(0, match.State.Players[0].Balance);
        Assert.AreEqual(16100, match.State.Players[1].Balance);
        Assert.AreEqual(new MatchDebt(0, 1, 5, 150, 1 + Options.DebtGraceRounds, MatchDebtPurpose.Rent),
            match.State.Debts!.Single());
    }

    [TestMethod]
    public void RentPromptClosesWhenTheCreditorForfeits()
    {
        var match = At(2, [new PropertyOwner(5, 1)]);
        Assert.IsNull(match.Act(0, MatchAction.Roll, Three));
        Assert.IsNull(match.Act(1, MatchAction.Forfeit, UnexpectedRoll));
        Assert.AreEqual(MatchPhase.End, match.State.Phase);
        Assert.IsNull(match.State.PendingRent);
        Assert.AreEqual(16000, match.State.Players[0].Balance);
    }

    [TestMethod]
    public void ACompanyInMortgageDoesNotChargeItsRent()
    {
        var match = At(9, [new PropertyOwner(12, 1, true), new PropertyOwner(28, 1)]);
        Assert.IsNull(match.Act(0, MatchAction.Roll, Three));
        Assert.AreEqual(16000, match.State.Players[0].Balance);
        Assert.IsNull(match.State.PendingRent);
        Assert.AreEqual("land_mortgaged", match.State.LastEvent!.Kind);
    }

    [TestMethod]
    [DataRow(1, 2000)]
    [DataRow(33, 1000)]
    public void FeeTilesChargeTheirOwnConfiguredAmounts(int start, int fee)
    {
        var match = At(start, []);
        Assert.IsNull(match.Act(0, MatchAction.Roll, Three));
        Assert.AreEqual(16000 - fee, match.State.Players[0].Balance);
        Assert.AreEqual("board_fee", match.State.LastEvent!.Kind);
    }

    private static ClassicMatch WithOffer()
    {
        var state = Initial();
        state.Players[0] = state.Players[0] with { Position = 1 };
        return Create(state with { Phase = MatchPhase.Offer });
    }

    private static ClassicMatch Prisoner(int cash = 16000, PropertyOwner[]? properties = null)
    {
        var state = Initial();
        state.Players[0] = state.Players[0] with { Position = 10, Jailed = true, JailAttempts = 2, Balance = cash };
        return Create(state with { Properties = properties ?? [] });
    }

    private static ClassicMatch At(int position, PropertyOwner[] properties)
    {
        var state = Initial();
        state.Players[0] = state.Players[0] with { Position = position };
        return Create(state with { Properties = properties });
    }

    private static MatchState Initial() => ClassicMatch.Create([new(0, 0), new(1, 1), new(2, 2)], Options);
    private static ClassicMatch Create(MatchState state) =>
        new(Board, Options, state, choose: _ => 0, chanceCards: Catalog.GetEvents(MatchConfiguration.Perimeter), marketRules: true);
    private static DiceRoll Three() => new(1, 2);
    private static DiceRoll UnexpectedRoll() => throw new AssertFailedException("This action must not roll dice.");
}
