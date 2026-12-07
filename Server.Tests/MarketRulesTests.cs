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
        Assert.AreEqual(1000, room.Snapshot(1).ExactStartBonus);
        Assert.AreEqual("market-chanel", Board[1].Id);
        Assert.AreEqual(600, Board[1].Price);
        Assert.AreEqual("market-vk", Board[11].Id);
        Assert.AreEqual("market-nokia", Board[39].Id);
        Assert.HasCount(40, Board);
    }

    [TestMethod]
    [DataRow(37, 0, 3000)]
    [DataRow(38, 1, 2000)]
    [DataRow(0, 3, 0)]
    public void LapIncomeRewardsAnExactStopAtStart(int from, int destination, int income)
    {
        var match = At(from, []);
        Assert.IsNull(match.Act(0, MatchAction.Roll, Three));
        Assert.AreEqual(destination, match.State.Players[0].Position);
        Assert.AreEqual(Options.StartingCash + income, match.State.Players[0].Balance);
        Assert.AreEqual(income, match.State.LastEvent!.Amount);
    }

    [TestMethod]
    public void ExactStartAddsOneThousandToTheConfiguredLapIncome()
    {
        var state = Initial();
        state.Players[0] = state.Players[0] with { Position = 37 };
        var match = new ClassicMatch(Board, Options with { LapBonus = 750 }, state, marketRules: true);
        Assert.IsNull(match.Act(0, MatchAction.Roll, Three));
        Assert.AreEqual(Options.StartingCash + 1750, match.State.Players[0].Balance);
    }

    [TestMethod]
    public void WalkingBackwardToStartDoesNotPayLapIncome()
    {
        var match = At(0, [], chances: [new ChanceCard("reverse", "Обратный ход", "reverse")]);
        Assert.IsNull(match.Act(0, MatchAction.Roll, () => new DiceRoll(1, 1)));
        Assert.IsNull(match.Act(0, MatchAction.ConfirmEvent, UnexpectedRoll));
        Assert.AreEqual(0, match.State.Players[0].Position);
        Assert.AreEqual(Options.StartingCash, match.State.Players[0].Balance);
    }

    [TestMethod]
    public void TeleportingToStartDoesNotPayLapIncome()
    {
        var match = At(4, [], chances: [new ChanceCard("teleport", "Телепорт", "teleport")]);
        Assert.IsNull(match.Act(0, MatchAction.Roll, Three));
        Assert.IsNull(match.Act(0, MatchAction.ConfirmEvent, UnexpectedRoll));
        Assert.AreEqual(0, match.State.Players[0].Position);
        Assert.AreEqual(Options.StartingCash, match.State.Players[0].Balance);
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
    public void JailPaymentRequiresTheFullAmountAndCanBeUnlockedByMortgaging()
    {
        var match = Prisoner(300, [new PropertyOwner(1, 0)]);
        Assert.IsNull(match.Act(0, MatchAction.Roll, Three));
        Assert.AreEqual(300, match.State.Players[0].Balance);
        Assert.IsNull(match.State.Debts);

        Assert.AreEqual("insufficient_funds", match.Act(0, MatchAction.JailPay, UnexpectedRoll));
        Assert.AreEqual(300, match.State.Players[0].Balance);
        Assert.AreEqual(MatchPhase.JailPayment, match.State.Phase);
        Assert.IsNull(match.State.Debts);
        Assert.IsTrue(match.State.Players[0].Jailed);
        Assert.IsNull(match.Act(0, MatchAction.Mortgage, UnexpectedRoll, 1));
        Assert.AreEqual(600, match.State.Players[0].Balance);
        Assert.IsTrue(match.State.Players[0].Jailed);
        Assert.IsNull(match.Act(0, MatchAction.JailPay, UnexpectedRoll));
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
        Assert.AreEqual(0, resumed.State.TurnIndex);
        Assert.AreEqual(MatchPhase.End, resumed.State.Phase);
        Assert.IsNull(resumed.Act(0, MatchAction.End, UnexpectedRoll));
        Assert.AreEqual(MatchPhase.Start, resumed.State.Phase);
        Assert.AreEqual(1, resumed.State.ActionSeat);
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
        Assert.AreEqual(0, match.State.TurnIndex);
        Assert.AreEqual(MatchPhase.End, match.State.Phase);
    }

    [TestMethod]
    public void AuctionWaitsForAnExplicitAnswerFromEveryEligiblePlayerEvenWithoutCash()
    {
        var state = WithOffer().State;
        state.Players[1] = state.Players[1] with { Balance = 0 };
        state.Players[2] = state.Players[2] with { Balance = 0 };
        var match = Create(state);
        Assert.IsNull(match.Act(0, MatchAction.End, UnexpectedRoll));

        var resumed = Create(JsonSerializer.Deserialize<MatchState>(JsonSerializer.Serialize(match.State))!);
        Assert.AreEqual(MatchPhase.Auction, resumed.State.Phase);
        Assert.AreEqual(1, resumed.State.Auction!.BidderSeat);
        Assert.AreEqual(new MatchEvent("auction_offer", 1, 1, 700), resumed.State.LastEvent);
        Assert.AreEqual("insufficient_funds", resumed.Act(1, MatchAction.AuctionBid, UnexpectedRoll));
        Assert.AreEqual(1, resumed.State.Auction.BidderSeat);
        Assert.IsNull(resumed.Act(1, MatchAction.AuctionPass, UnexpectedRoll));
        Assert.AreEqual(2, resumed.State.Auction.BidderSeat);
        Assert.AreEqual(700, resumed.State.Auction.NextBid);
        Assert.IsNull(resumed.Act(2, MatchAction.AuctionPass, UnexpectedRoll));
        Assert.IsNull(resumed.State.Auction);
        Assert.HasCount(0, resumed.State.Properties);
    }

    [TestMethod]
    public void BidderCanSellAndMortgageOwnAssetsWithoutEndingOrTakingOverTheTurn()
    {
        var state = WithOffer().State;
        state.Players[1] = state.Players[1] with { Balance = 0 };
        var match = Create(state with { Properties = [new(6, 1, Level: 1), new(11, 0)] });
        Assert.IsNull(match.Act(0, MatchAction.End, UnexpectedRoll));

        Assert.AreEqual("auction_in_progress", match.Act(0, MatchAction.Mortgage, UnexpectedRoll, 11));
        Assert.AreEqual("invalid_mortgage", match.Act(1, MatchAction.Mortgage, UnexpectedRoll, 11));
        Assert.IsNull(match.Act(1, MatchAction.SellBranch, UnexpectedRoll, 6));
        Assert.AreEqual(new MatchEvent("sell_branch", 1, 6, 250), match.State.LastEvent);
        Assert.AreEqual("insufficient_funds", match.Act(1, MatchAction.AuctionBid, UnexpectedRoll));
        Assert.IsNull(match.Act(1, MatchAction.Mortgage, UnexpectedRoll, 6));
        Assert.AreEqual(new MatchEvent("mortgage", 1, 6, 500), match.State.LastEvent);
        Assert.AreEqual(750, match.State.Players[1].Balance);
        Assert.AreEqual(16000, match.State.Players[0].Balance);
        Assert.AreEqual(0, match.State.TurnIndex);
        Assert.AreEqual(1, match.State.Auction!.BidderSeat);
        Assert.AreEqual(700, match.State.Auction.NextBid);

        Assert.IsNull(match.Act(1, MatchAction.AuctionBid, UnexpectedRoll));
        Assert.AreEqual("auction_in_progress", match.Act(1, MatchAction.Redeem, UnexpectedRoll, 6));
        Assert.IsNull(match.Act(2, MatchAction.AuctionPass, UnexpectedRoll));
        Assert.AreEqual(50, match.State.Players[1].Balance);
        Assert.AreEqual(new PropertyOwner(1, 1), match.State.Properties.Single(property => property.Position == 1));
    }

    [TestMethod]
    public void BidderMayConfirmAnOutstandingDebtAndThenBid()
    {
        var state = WithOffer().State;
        state.Players[1] = state.Players[1] with { Balance = 900 };
        var match = Create(state with { Debts = [new(1, 0, 1, 150, 5, MatchDebtPurpose.Rent)] });
        Assert.IsNull(match.Act(0, MatchAction.End, UnexpectedRoll));
        Assert.AreEqual(1, match.State.Auction!.BidderSeat);
        Assert.AreEqual("insufficient_funds", match.Act(1, MatchAction.AuctionBid, UnexpectedRoll));
        Assert.IsNull(match.Act(1, MatchAction.Pay, UnexpectedRoll));
        Assert.HasCount(0, match.State.Debts!);
        Assert.AreEqual(750, match.State.Players[1].Balance);
        Assert.AreEqual(16150, match.State.Players[0].Balance);
        Assert.AreEqual(0, match.State.TurnIndex);
        Assert.IsNull(match.Act(1, MatchAction.AuctionBid, UnexpectedRoll));
    }

    [TestMethod]
    public void RaisingCashDoesNotAutomaticallyPayAnOutstandingDebt()
    {
        var state = Initial() with
        {
            Properties = [new(1, 0)],
            Debts = [new(0, 1, 3, 250, 5, MatchDebtPurpose.Rent)]
        };
        state.Players[0] = state.Players[0] with { Balance = 0 };
        var match = Create(state);
        Assert.IsNull(match.Act(0, MatchAction.Mortgage, UnexpectedRoll, 1));
        Assert.AreEqual(300, match.State.Players[0].Balance);
        Assert.AreEqual(16000, match.State.Players[1].Balance);
        Assert.HasCount(1, match.State.Debts!);
        Assert.IsNull(match.Act(0, MatchAction.PayDebt, UnexpectedRoll));
        Assert.AreEqual(50, match.State.Players[0].Balance);
        Assert.AreEqual(16250, match.State.Players[1].Balance);
        Assert.HasCount(0, match.State.Debts!);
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
        Assert.AreEqual(MatchPhase.Payment, match.State.Phase);
        Assert.AreEqual(new MatchPaymentCharge(rent, 1), match.State.PaymentDue!.Charges.Single());
        Assert.AreEqual(16000, match.State.Players[0].Balance);
        Assert.AreEqual(16000, match.State.Players[1].Balance);
        Assert.IsNull(match.Act(0, MatchAction.Pay, UnexpectedRoll));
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
        Assert.AreEqual(rent, match.State.PaymentDue!.Amount);
        Assert.AreEqual(16000, match.State.Players[0].Balance);
        Assert.AreEqual(new RentQuote(150 * count, true), RentQuote.For(Board, games[0], games));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void RentPromptSurvivesReloadAndPaymentKeepsTheEarnedDouble(bool legacySave)
    {
        var match = At(1, [new PropertyOwner(3, 1)]);
        Assert.IsNull(match.Act(0, MatchAction.Roll, () => new DiceRoll(1, 1)));
        var rent = Board[3].Rent;
        var saved = legacySave ? match.State with { PendingPayment = null, PendingRent = new MatchRentPayment(1, rent) } : match.State;
        var resumed = Create(JsonSerializer.Deserialize<MatchState>(JsonSerializer.Serialize(saved))!);
        Assert.AreEqual(new MatchPaymentCharge(rent, 1), resumed.State.PaymentDue!.Charges.Single());
        Assert.AreEqual("invalid_match_action", resumed.Act(0, MatchAction.End, UnexpectedRoll));
        Assert.AreEqual("invalid_match_action", resumed.Act(0, MatchAction.Roll, UnexpectedRoll));
        Assert.AreEqual("not_your_turn", resumed.Act(1, MatchAction.Pay, UnexpectedRoll));
        Assert.IsNull(resumed.Act(0, MatchAction.Pay, UnexpectedRoll));
        Assert.AreEqual(MatchPhase.Roll, resumed.State.Phase);
        Assert.IsNull(resumed.State.PaymentDue);
        Assert.AreEqual("invalid_match_action", resumed.Act(0, MatchAction.Pay, UnexpectedRoll));
        Assert.AreEqual(16000 - rent, resumed.State.Players[0].Balance);
    }

    [TestMethod]
    public void InsufficientFundsBlockFullRentUntilThePlayerMortgagesAnAsset()
    {
        var state = Initial();
        state.Players[0] = state.Players[0] with { Balance = 100, Position = 2 };
        var match = Create(state with { Properties = [new PropertyOwner(5, 1), new PropertyOwner(1, 0)] });
        Assert.IsNull(match.Act(0, MatchAction.Roll, Three));
        Assert.IsNull(match.State.Debts);
        Assert.AreEqual(100, match.State.Players[0].Balance);
        Assert.AreEqual("insufficient_funds", match.Act(0, MatchAction.Pay, UnexpectedRoll));
        Assert.AreEqual(MatchPhase.Payment, match.State.Phase);
        Assert.AreEqual(100, match.State.Players[0].Balance);
        Assert.AreEqual(16000, match.State.Players[1].Balance);
        Assert.IsNull(match.State.Debts);
        Assert.IsNull(match.Act(0, MatchAction.Mortgage, UnexpectedRoll, 1));
        Assert.AreEqual(400, match.State.Players[0].Balance);
        Assert.AreEqual(MatchPhase.Payment, match.State.Phase);
        Assert.IsNull(match.Act(0, MatchAction.Pay, UnexpectedRoll));
        Assert.AreEqual(MatchPhase.End, match.State.Phase);
        Assert.AreEqual(150, match.State.Players[0].Balance);
        Assert.AreEqual(16250, match.State.Players[1].Balance);
        Assert.IsNull(match.State.PaymentDue);
    }

    [TestMethod]
    public void RentPromptClosesWhenTheCreditorForfeits()
    {
        var match = At(2, [new PropertyOwner(5, 1)]);
        Assert.IsNull(match.Act(0, MatchAction.Roll, Three));
        Assert.IsNull(match.Act(1, MatchAction.Forfeit, UnexpectedRoll));
        Assert.AreEqual(MatchPhase.End, match.State.Phase);
        Assert.IsNull(match.State.PaymentDue);
        Assert.AreEqual(16000, match.State.Players[0].Balance);
    }

    [TestMethod]
    public void ACompanyInMortgageDoesNotChargeItsRent()
    {
        var match = At(9, [new PropertyOwner(12, 1, true), new PropertyOwner(28, 1)]);
        Assert.IsNull(match.Act(0, MatchAction.Roll, Three));
        Assert.AreEqual(16000, match.State.Players[0].Balance);
        Assert.IsNull(match.State.PaymentDue);
        Assert.AreEqual("land_mortgaged", match.State.LastEvent!.Kind);
    }

    [TestMethod]
    [DataRow(1, 2000)]
    [DataRow(33, 1000)]
    public void FeeTilesOnlyChargeTheirConfiguredAmountsWhenConfirmed(int start, int fee)
    {
        var match = At(start, [], corner: "jackpot");
        Assert.IsNull(match.Act(0, MatchAction.Roll, Three));
        Assert.AreEqual(MatchPhase.Payment, match.State.Phase);
        Assert.AreEqual(fee, match.State.PaymentDue!.Amount);
        Assert.AreEqual(16000, match.State.Players[0].Balance);
        Assert.AreEqual(0, match.State.Jackpot);
        Assert.IsNull(match.Act(0, MatchAction.Pay, UnexpectedRoll));
        Assert.AreEqual(16000 - fee, match.State.Players[0].Balance);
        Assert.AreEqual(fee, match.State.Jackpot);
        Assert.AreEqual("board_fee", match.State.LastEvent!.Kind);
    }

    [TestMethod]
    [DataRow("fee", 400, 16000)]
    [DataRow("pay", 800, 16400)]
    public void ChanceChargesWaitForAConfirmation(string effect, int total, int recipientBalance)
    {
        var match = At(4, [], chances: [new ChanceCard("cost", "Событие", effect, 400)]);
        Assert.IsNull(match.Act(0, MatchAction.Roll, Three));
        Assert.AreEqual(MatchPhase.Payment, match.State.Phase);
        Assert.AreEqual(total, match.State.PaymentDue!.Amount);
        Assert.IsTrue(match.State.Players.All(player => player.Balance == 16000));
        Assert.IsNull(match.Act(0, MatchAction.Pay, UnexpectedRoll));
        Assert.AreEqual(16000 - total, match.State.Players[0].Balance);
        Assert.AreEqual(recipientBalance, match.State.Players[1].Balance);
        Assert.AreEqual(recipientBalance, match.State.Players[2].Balance);
        Assert.IsNull(match.State.PaymentDue);
    }

    [TestMethod]
    public void RouletteLossIsChargedAfterConfirmationWithoutRerolling()
    {
        var match = At(17, [], corner: "roulette", outcome: 1);
        Assert.IsNull(match.Act(0, MatchAction.Roll, Three));
        Assert.IsNull(match.Act(0, MatchAction.RoulettePlay, UnexpectedRoll));
        Assert.AreEqual(MatchPhase.Payment, match.State.Phase);
        Assert.AreEqual(Options.RouletteStake, match.State.PaymentDue!.Amount);
        Assert.AreEqual(16000, match.State.Players[0].Balance);
        Assert.AreEqual("invalid_match_action", match.Act(0, MatchAction.RoulettePass, UnexpectedRoll));
        Assert.IsNull(match.Act(0, MatchAction.Pay, UnexpectedRoll));
        Assert.AreEqual(16000 - Options.RouletteStake, match.State.Players[0].Balance);
        Assert.AreEqual("roulette_loss", match.State.LastEvent!.Kind);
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

    private static ClassicMatch At(int position, PropertyOwner[] properties, string corner = "park", int outcome = 0,
        IReadOnlyList<ChanceCard>? chances = null)
    {
        var state = Initial();
        state.Players[0] = state.Players[0] with { Position = position };
        return new ClassicMatch(Board, Options, state with { Properties = properties }, corner, _ => outcome,
            chances ?? Catalog.GetEvents(MatchConfiguration.Perimeter), marketRules: true);
    }

    private static MatchState Initial() => ClassicMatch.Create([new(0, 0), new(1, 1), new(2, 2)], Options);
    private static ClassicMatch Create(MatchState state) =>
        new(Board, Options, state, choose: _ => 0, chanceCards: Catalog.GetEvents(MatchConfiguration.Perimeter), marketRules: true);
    private static DiceRoll Three() => new(1, 2);
    private static DiceRoll UnexpectedRoll() => throw new AssertFailedException("This action must not roll dice.");
}
