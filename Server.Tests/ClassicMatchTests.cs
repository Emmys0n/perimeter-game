using Microsoft.VisualStudio.TestTools.UnitTesting;
using Perimeter.Server.Matches;
using Perimeter.Server.Rooms;

[assembly: Parallelize(Scope = ExecutionScope.MethodLevel)]

namespace Perimeter.Server.Tests;

[TestClass]
public sealed class ClassicMatchTests
{
    private static readonly TileRule[] Board = Enumerable.Range(0, 8)
        .Select(index => index == 2 ? new TileRule("property", "group", 100, 40, null)
            : new TileRule("corner-" + index, null, 0, 0, "park")).ToArray();

    [TestMethod]
    public void RollBuyAndRentApplyInTurnOrder()
    {
        var match = Start();
        Assert.AreEqual("not_your_turn", match.Act(1, MatchAction.Roll, UnexpectedRoll));
        Assert.IsNull(match.Act(0, MatchAction.Roll, RollTwo));
        Assert.AreEqual(MatchPhase.Offer, match.State.Phase);
        Assert.AreEqual("invalid_match_action", match.Act(0, MatchAction.Roll, UnexpectedRoll));
        Assert.IsNull(match.Act(0, MatchAction.Buy, UnexpectedRoll));
        Assert.AreEqual(new PropertyOwner(2, 0), match.State.Properties.Single());
        Assert.AreEqual(1400, match.State.Players[0].Balance);
        Assert.IsNull(match.Act(0, MatchAction.End, UnexpectedRoll));
        Assert.IsNull(match.Act(1, MatchAction.Roll, RollTwo));
        Assert.AreEqual(1440, match.State.Players[0].Balance);
        Assert.AreEqual(1460, match.State.Players[1].Balance);
    }

    [TestMethod]
    public void AnUnpaidRentEliminatesThePlayerAndReturnsProperty()
    {
        var initial = ClassicMatch.Create([new(0, 0), new(1, 1)], MatchOptions.Default);
        initial.Players[1] = initial.Players[1] with { Balance = 20 };
        var match = new ClassicMatch(Board, MatchOptions.Default,
            initial with { TurnIndex = 1, Properties = [new(2, 0), new(3, 1)] });

        Assert.IsNull(match.Act(1, MatchAction.Roll, RollTwo));
        Assert.AreEqual(MatchPhase.Finished, match.State.Phase);
        Assert.IsTrue(match.State.Players[1].Eliminated);
        Assert.AreEqual(1520, match.State.Players[0].Balance);
        Assert.AreEqual(new PropertyOwner(2, 0), match.State.Properties.Single());
        CollectionAssert.AreEqual(new[] { 0 }, match.State.Winners);
    }

    [TestMethod]
    public void CrossingStartPaysTheConfiguredBonus()
    {
        var options = new MatchOptions(1000, 325, 10);
        var initial = ClassicMatch.Create([new(0, 0), new(1, 1)], options);
        initial.Players[0] = initial.Players[0] with { Position = 7 };
        var match = new ClassicMatch(Board, options, initial);

        Assert.IsNull(match.Act(0, MatchAction.Roll, RollTwo));
        Assert.AreEqual(1, match.State.Players[0].Position);
        Assert.AreEqual(1325, match.State.Players[0].Balance);
    }

    [TestMethod]
    public void RoundLimitEndsATiedMatchWithoutChoosingAnArbitraryWinner()
    {
        var match = Start(new MatchOptions(1000, 0, 1));
        Assert.IsNull(match.Act(0, MatchAction.Roll, RollTwo));
        Assert.IsNull(match.Act(0, MatchAction.End, UnexpectedRoll));
        Assert.IsNull(match.Act(1, MatchAction.Roll, RollTwo));
        Assert.IsNull(match.Act(1, MatchAction.End, UnexpectedRoll));
        Assert.AreEqual(MatchPhase.Finished, match.State.Phase);
        CollectionAssert.AreEqual(new[] { 0, 1 }, match.State.Winners);
    }

    [TestMethod]
    public void TeammatesDoNotPayRentAndWinTogether()
    {
        var options = MatchOptions.Default;
        var state = ClassicMatch.Create([new(0, 0), new(1, 0), new(2, 1), new(3, 1)], options);
        var match = new ClassicMatch(Board, options, state with { TurnIndex = 1, Properties = [new(2, 0)] });
        Assert.IsNull(match.Act(1, MatchAction.Roll, RollTwo));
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

        Assert.IsNull(room.Play(4, 3, MatchAction.Roll, boards, RollTwo));
        Assert.AreEqual("match_changed", room.Play(4, 3, MatchAction.Roll, boards, UnexpectedRoll));
        Assert.AreEqual(4, room.Revision);
        Assert.AreEqual(2, room.Game!.Players[0].Position);
    }

    private static ClassicMatch Start(MatchOptions? custom = null)
    {
        var options = custom ?? MatchOptions.Default;
        return new ClassicMatch(Board, options, ClassicMatch.Create([new(0, 0), new(1, 1)], options));
    }

    private static DiceRoll RollTwo() => new(1, 1);
    private static DiceRoll UnexpectedRoll() => throw new AssertFailedException("This action must not roll dice.");
}
