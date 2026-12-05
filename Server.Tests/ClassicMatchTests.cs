using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Perimeter.Server.Matches;
using Perimeter.Server.Rooms;

[assembly: Parallelize(Scope = ExecutionScope.MethodLevel)]

namespace Perimeter.Server.Tests;

[TestClass]
public sealed class ClassicMatchTests
{
    private static readonly TileRule[] Board = Enumerable.Range(0, 16).Select(index => index switch
    {
        2 or 3 => new TileRule("property-" + index, "group", 100, 40, null),
        8 => new TileRule("jail", null, 0, 0, "penalty"),
        12 => new TileRule("go-to-jail", null, 0, 0, "send-to-penalty"),
        _ => new TileRule("corner-" + index, null, 0, 0, "park")
    }).ToArray();

    [TestMethod]
    public void RollBuyAndRentApplyInTurnOrder()
    {
        var match = Start();
        Assert.AreEqual("not_your_turn", match.Act(1, MatchAction.Roll, UnexpectedRoll));
        Assert.IsNull(match.Act(0, MatchAction.Roll, NonDouble));
        Assert.AreEqual(MatchPhase.Offer, match.State.Phase);
        Assert.AreEqual("invalid_match_action", match.Act(0, MatchAction.Roll, UnexpectedRoll));
        Assert.IsNull(match.Act(0, MatchAction.Buy, UnexpectedRoll));
        Assert.AreEqual(new PropertyOwner(3, 0), match.State.Properties.Single());
        Assert.AreEqual(1400, match.State.Players[0].Balance);
        Assert.IsNull(match.Act(0, MatchAction.End, UnexpectedRoll));
        Assert.IsNull(match.Act(1, MatchAction.Roll, NonDouble));
        Assert.AreEqual(1440, match.State.Players[0].Balance);
        Assert.AreEqual(1460, match.State.Players[1].Balance);
        Assert.IsNull(match.Act(1, MatchAction.End, UnexpectedRoll));
        Assert.AreEqual(new MatchEvent("rent", 1, 3, 40), match.State.RecentEvents!.Last());
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void FirstDoubleWaitsForCellActionAndSecondDoubleEndsTurn(bool buy)
    {
        var match = Start();
        Assert.IsNull(match.Act(0, MatchAction.Roll, Double));
        Assert.AreEqual(MatchPhase.Offer, match.State.Phase);
        Assert.AreEqual("invalid_match_action", match.Act(0, MatchAction.Roll, UnexpectedRoll));
        Assert.IsNull(match.Act(0, buy ? MatchAction.Buy : MatchAction.End, UnexpectedRoll));
        Assert.AreEqual(MatchPhase.Roll, match.State.Phase);
        Assert.AreEqual(0, match.State.TurnIndex);
        Assert.IsNull(match.Act(0, MatchAction.Roll, Double));
        Assert.AreEqual(8, match.State.Players[0].Position);
        Assert.IsTrue(match.State.Players[0].Jailed);
        Assert.AreEqual(1, match.State.TurnIndex);
    }

    [TestMethod]
    public void GoingToJailByTileEndsTurnEvenOnADouble()
    {
        var match = Start();
        Assert.IsNull(match.Act(0, MatchAction.Roll, () => new DiceRoll(6, 6)));
        Assert.AreEqual(8, match.State.Players[0].Position);
        Assert.IsTrue(match.State.Players[0].Jailed);
        Assert.AreEqual(1, match.State.TurnIndex);
    }

    [TestMethod]
    public void ADoubleReleasesFromJailWithoutARepeatRoll()
    {
        var match = InJail();
        Assert.IsNull(match.Act(0, MatchAction.Roll, Double));
        Assert.IsFalse(match.State.Players[0].Jailed);
        Assert.AreEqual(10, match.State.Players[0].Position);
        Assert.AreEqual(1500, match.State.Players[0].Balance);
        Assert.AreEqual(MatchPhase.End, match.State.Phase);
        Assert.AreEqual("invalid_match_action", match.Act(0, MatchAction.Roll, UnexpectedRoll));
    }

    [TestMethod]
    public void ThirdFailedJailAttemptChargesFeeAndUsesTheSameRoll()
    {
        var match = InJail();
        for (var attempt = 1; attempt <= 2; attempt++)
        {
            Assert.IsNull(match.Act(0, MatchAction.Roll, NonDouble));
            Assert.AreEqual(attempt, match.State.Players[0].JailAttempts);
            Assert.AreEqual(8, match.State.Players[0].Position);
            Assert.AreEqual("invalid_match_action", match.Act(0, MatchAction.Roll, UnexpectedRoll));
            Assert.IsNull(match.Act(0, MatchAction.End, UnexpectedRoll));
            FinishTurn(match);
        }

        Assert.IsNull(match.Act(0, MatchAction.Roll, NonDouble));
        Assert.IsFalse(match.State.Players[0].Jailed);
        Assert.AreEqual(11, match.State.Players[0].Position);
        Assert.AreEqual(1000, match.State.Players[0].Balance);
        Assert.IsTrue(match.State.RecentEvents!.Contains(new MatchEvent("jail_fee", 0, 8, 500)));
    }

    [TestMethod]
    public void UnpaidJailFeeIsARecoverableDebtAndCanUseTheSavedRoll()
    {
        var match = InJail(balance: 450, attempts: 2, properties: [new(2, 0)]);
        Assert.IsNull(match.Act(0, MatchAction.Roll, NonDouble));
        Assert.AreEqual(new DiceRoll(1, 2), match.State.Players[0].ReleaseRoll);
        Assert.AreEqual(new MatchDebt(0, null, 8, 50, 6, MatchDebtPurpose.Jail), match.State.Debts!.Single());
        Assert.IsNull(match.Act(0, MatchAction.Mortgage, UnexpectedRoll, 2));
        Assert.IsEmpty(match.State.Debts!);
        Assert.IsFalse(match.State.Players[0].Jailed);
        Assert.AreEqual(11, match.State.Players[0].Position);
        Assert.IsTrue(match.State.Properties.Single().Mortgaged);
    }

    [TestMethod]
    public void MortgagingPaysRentDebtAndRedeemingRestoresRent()
    {
        var state = NewState();
        state.Players[0] = state.Players[0] with { Balance = 20 };
        var match = new ClassicMatch(Board, MatchOptions.Default, state with { Properties = [new(2, 0), new(3, 1)] });
        Assert.IsNull(match.Act(0, MatchAction.Roll, NonDouble));
        Assert.AreEqual(new MatchDebt(0, 1, 3, 20, 6, MatchDebtPurpose.Rent), match.State.Debts!.Single());
        Assert.AreEqual("invalid_mortgage", match.Act(0, MatchAction.Mortgage, UnexpectedRoll, 3));
        Assert.IsNull(match.Act(0, MatchAction.Mortgage, UnexpectedRoll, 2));
        Assert.IsEmpty(match.State.Debts!);
        Assert.AreEqual(30, match.State.Players[0].Balance);
        Assert.AreEqual(1540, match.State.Players[1].Balance);
        Assert.AreEqual("insufficient_funds", match.Act(0, MatchAction.Redeem, UnexpectedRoll, 2));
        Assert.IsNull(match.Act(0, MatchAction.End, UnexpectedRoll));
        Assert.IsNull(match.Act(1, MatchAction.Roll, Double));
        Assert.AreEqual(30, match.State.Players[0].Balance);
        Assert.AreEqual(1540, match.State.Players[1].Balance);
        Assert.AreEqual(MatchPhase.Roll, match.State.Phase);

        match.State.Players[0] = match.State.Players[0] with { Balance = 90, Position = 5 };
        match.State.Players[1] = match.State.Players[1] with { Position = 15 };
        FinishTurn(match);
        Assert.IsNull(match.Act(0, MatchAction.Redeem, UnexpectedRoll, 2));
        Assert.IsFalse(match.State.Properties[0].Mortgaged);
        FinishTurn(match);
        match.State.Players[1] = match.State.Players[1] with { Position = 15 };
        var balance = match.State.Players[0].Balance;
        Assert.IsNull(match.Act(1, MatchAction.Roll, NonDouble));
        Assert.AreEqual(balance + 40, match.State.Players[0].Balance);
    }

    [TestMethod]
    public void APlayerCanRaiseCashForAnOpenPurchaseOffer()
    {
        var state = NewState();
        state.Players[0] = state.Players[0] with { Balance = 75 };
        var match = new ClassicMatch(Board, MatchOptions.Default, state with { Properties = [new(2, 0)] });
        Assert.IsNull(match.Act(0, MatchAction.Roll, NonDouble));
        Assert.AreEqual("insufficient_funds", match.Act(0, MatchAction.Buy, UnexpectedRoll));
        Assert.IsNull(match.Act(0, MatchAction.Mortgage, UnexpectedRoll, 2));
        Assert.IsNull(match.Act(0, MatchAction.Buy, UnexpectedRoll));
        Assert.AreEqual(25, match.State.Players[0].Balance);
        Assert.AreEqual(new PropertyOwner(3, 0), match.State.Properties.Last());
    }

    [TestMethod]
    public void BankruptcyWaitsForFiveMoreTurnsAndReleasesMortgagedProperty()
    {
        var options = MatchOptions.Default with { LapBonus = 0, RoundLimit = 1 };
        var state = ClassicMatch.Create([new(0, 0), new(1, 0), new(2, 1), new(3, 1)], options);
        state.Players[0] = state.Players[0] with { Balance = 0 };
        var match = new ClassicMatch(Board, options, state with { Properties = [new(2, 0, true), new(3, 2)] });

        Assert.IsNull(match.Act(0, MatchAction.Roll, NonDouble));
        Assert.AreEqual(6, match.State.Debts!.Single().DueRound);
        for (var round = 1; round <= 6; round++)
        {
            Assert.AreEqual(round, match.State.Round);
            Assert.IsTrue(match.State.Properties.Any(property => property.Position == 2));
            Assert.IsFalse(match.State.Players[0].Eliminated);
            FinishTurn(match);
            if (round == 6) break;
            while (match.State.TurnIndex != 0) FinishTurn(match);
        }

        Assert.IsTrue(match.State.Players[0].Eliminated);
        Assert.AreNotEqual(MatchPhase.Finished, match.State.Phase);
        Assert.AreEqual(1, match.State.TurnIndex);
        Assert.IsFalse(match.State.Properties.Any(property => property.Position == 2));
        Assert.IsNull(match.Act(1, MatchAction.Roll, () => new DiceRoll(5, 5)));
        Assert.AreEqual(MatchPhase.Offer, match.State.Phase);
        Assert.IsNull(match.Act(1, MatchAction.Buy, UnexpectedRoll));
        Assert.IsNull(match.Act(1, MatchAction.Forfeit, UnexpectedRoll));
        Assert.AreEqual(MatchPhase.Finished, match.State.Phase);
        CollectionAssert.AreEqual(new[] { 2, 3 }, match.State.Winners);
    }

    [TestMethod]
    public void CrossingStartPaysTheConfiguredBonus()
    {
        var options = new MatchOptions(1000, 325, 10);
        var initial = NewState(options);
        initial.Players[0] = initial.Players[0] with { Position = 15 };
        var match = new ClassicMatch(Board, options, initial);
        Assert.IsNull(match.Act(0, MatchAction.Roll, NonDouble));
        Assert.AreEqual(2, match.State.Players[0].Position);
        Assert.AreEqual(1325, match.State.Players[0].Balance);
    }

    [TestMethod]
    public void RoundLimitEndsATiedMatchWithoutChoosingAnArbitraryWinner()
    {
        var match = Start(new MatchOptions(1000, 0, 1));
        FinishTurn(match);
        FinishTurn(match);
        Assert.AreEqual(MatchPhase.Finished, match.State.Phase);
        CollectionAssert.AreEqual(new[] { 0, 1 }, match.State.Winners);
    }

    [TestMethod]
    public void TeammatesDoNotPayRentAndWinTogether()
    {
        var options = MatchOptions.Default;
        var state = ClassicMatch.Create([new(0, 0), new(1, 0), new(2, 1), new(3, 1)], options);
        var match = new ClassicMatch(Board, options, state with { TurnIndex = 1, Properties = [new(3, 0)] });
        Assert.IsNull(match.Act(1, MatchAction.Roll, NonDouble));
        Assert.AreEqual(options.StartingCash, match.State.Players[1].Balance);
        Assert.IsNull(match.Act(2, MatchAction.Forfeit, UnexpectedRoll));
        Assert.IsNull(match.Act(3, MatchAction.Forfeit, UnexpectedRoll));
        Assert.AreEqual(MatchPhase.Finished, match.State.Phase);
        CollectionAssert.AreEqual(new[] { 0, 1 }, match.State.Winners);
    }

    [TestMethod]
    public void StaleRoomRevisionDoesNotRollAgain()
    {
        var room = new Room("TESTROOM", 4, "free", "city", "park", "compact", MatchOptions.Default,
            new MatchConfiguration("compact", 32, MatchConfiguration.ClassicVersion), null, 3,
            [new(4, "First", 0, true, true), new(6, "Second", 1, true, true)]);
        var boards = new BoardRulesCatalog();

        Assert.IsNull(room.Play(4, 3, MatchAction.Roll, boards, NonDouble));
        Assert.AreEqual("match_changed", room.Play(4, 3, MatchAction.Roll, boards, UnexpectedRoll));
        Assert.AreEqual(4, room.Revision);
        Assert.AreEqual(3, room.Game!.Players[0].Position);
    }

    [TestMethod]
    public void LegacySnapshotsKeepBalancesAndUseNewJailDefaults()
    {
        var options = JsonSerializer.Deserialize<MatchOptions>("""{"StartingCash":900,"LapBonus":75,"RoundLimit":30}""")!;
        Assert.AreEqual(new MatchOptions(900, 75, 30, 500, 5), options);
        var state = JsonSerializer.Deserialize<MatchState>("""
            {"Round":2,"TurnIndex":0,"Phase":0,"LastRoll":null,"LastEvent":null,"Winners":[],
             "Properties":[{"Position":3,"Seat":1}],
             "Players":[{"Seat":0,"Team":0,"Position":0,"Balance":98,"Eliminated":false},
                        {"Seat":1,"Team":1,"Position":3,"Balance":25,"Eliminated":false}]}
            """)!;
        var match = new ClassicMatch(Board, options, state);
        Assert.IsNull(match.Act(0, MatchAction.Roll, NonDouble));
        Assert.AreEqual(58, match.State.Players[0].Balance);
        Assert.AreEqual(65, match.State.Players[1].Balance);
    }

    [TestMethod]
    public void OldRoomAndOutstandingDebtRespectNewMinimum()
    {
        var options = MatchOptions.Default with { DebtGraceRounds = 3 };
        var state = NewState(options) with { Debts = [new(0, 1, 3, 20, 4)] };
        var room = new Room("TESTROOM", 4, "free", "city", "park", "compact", options,
            new MatchConfiguration("compact", 32, MatchConfiguration.ClassicVersion), state, 3,
            [new(4, "First", 0, true, true), new(6, "Second", 1, true, true)]);

        Assert.IsFalse(options.IsValid());
        Assert.AreEqual(5, room.Settings.Economy.DebtGraceRounds);
        Assert.AreEqual(6, room.Snapshot(4).Game!.Players[0].DebtDueRound);
    }

    private static ClassicMatch InJail(int balance = 1500, int attempts = 0, PropertyOwner[]? properties = null)
    {
        var state = NewState();
        state.Players[0] = state.Players[0] with { Position = 8, Jailed = true, Balance = balance, JailAttempts = attempts };
        return new ClassicMatch(Board, MatchOptions.Default, state with { Properties = properties ?? [] });
    }

    private static ClassicMatch Start(MatchOptions? custom = null) =>
        new(Board, custom ?? MatchOptions.Default, NewState(custom));

    private static MatchState NewState(MatchOptions? options = null) =>
        ClassicMatch.Create([new(0, 0), new(1, 1)], options ?? MatchOptions.Default);

    private static void FinishTurn(ClassicMatch match)
    {
        var seat = match.State.Players[match.State.TurnIndex].Seat;
        if (match.State.Phase == MatchPhase.Roll)
            Assert.IsNull(match.Act(seat, MatchAction.Roll, NonDouble));
        if (match.State.Phase is MatchPhase.Offer or MatchPhase.End)
            Assert.IsNull(match.Act(seat, MatchAction.End, UnexpectedRoll));
    }

    private static DiceRoll Double() => new(1, 1);
    private static DiceRoll NonDouble() => new(1, 2);
    private static DiceRoll UnexpectedRoll() => throw new AssertFailedException("This action must not roll dice.");
}
