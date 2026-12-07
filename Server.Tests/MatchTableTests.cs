using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Perimeter.Server.Matches;
using Perimeter.Server.Rooms;

namespace Perimeter.Server.Tests;

[TestClass]
public sealed class MatchTableTests
{
    private static readonly BoardRulesCatalog Catalog = new();
    private static readonly IReadOnlyList<TileRule> Board = Catalog.Get(new MatchConfiguration("perimeter", 40,
        MatchConfiguration.PerimeterReleaseVersion));

    [TestMethod]
    public void ElevenFromStartReachesWave()
    {
        var match = Create();

        Assert.IsNull(match.Act(0, MatchAction.Roll, () => new DiceRoll(5, 6)));
        Assert.AreEqual(11, match.State.Players[0].Position);
        Assert.AreEqual("wave", Board[11].Id);
        Assert.IsFalse(match.State.Players[0].Jailed);
        Assert.AreEqual(MatchPhase.Offer, match.State.Phase);
        Assert.AreEqual(new DiceRoll(5, 6), match.State.LastEvent!.Dice);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void ReleaseStaysInTheRestHalfUntilTheNextTurn(bool rolledDouble)
    {
        var match = Create();

        Assert.IsNull(match.Act(0, MatchAction.Roll, () => new DiceRoll(4, 6)));
        Assert.AreEqual(10, match.State.Players[0].Position);
        Assert.IsTrue(match.State.Players[0].Jailed);

        var state = match.State with { TurnIndex = 0 };
        if (!rolledDouble) state.Players[0] = state.Players[0] with { JailAttempts = 2 };
        var release = new ClassicMatch(Board, MatchOptions.Default, state);
        Assert.IsNull(release.Act(0, MatchAction.Roll, () => rolledDouble ? new DiceRoll(2, 2) : new DiceRoll(1, 2)));
        Assert.AreEqual(10, release.State.Players[0].Position);
        Assert.IsFalse(release.State.Players[0].Jailed);
        Assert.AreEqual(rolledDouble ? 1500 : 1000, release.State.Players[0].Balance);
        Assert.AreEqual(MatchPhase.End, release.State.Phase);
    }

    [TestMethod]
    public void PrisonerCanPayForReleaseWithoutRolling()
    {
        var match = Create();
        Assert.IsNull(match.Act(0, MatchAction.Roll, () => new DiceRoll(4, 6)));
        var buyout = new ClassicMatch(Board, MatchOptions.Default, match.State with { TurnIndex = 0 });

        Assert.AreEqual("not_your_turn", buyout.Act(1, MatchAction.JailBuyout, UnexpectedRoll));
        Assert.IsNull(buyout.Act(0, MatchAction.JailBuyout, UnexpectedRoll));
        Assert.AreEqual(1000, buyout.State.Players[0].Balance);
        Assert.AreEqual(10, buyout.State.Players[0].Position);
        Assert.IsFalse(buyout.State.Players[0].Jailed);
        Assert.AreEqual(MatchPhase.End, buyout.State.Phase);
        Assert.AreEqual(match.State.RollNumber, buyout.State.RollNumber);
        CollectionAssert.AreEqual(new[] { "jail_fee", "jail_release" },
            buyout.State.RecentEvents!.TakeLast(2).Select(item => item.Kind).ToArray());
        Assert.AreEqual("invalid_match_action", buyout.Act(0, MatchAction.JailBuyout, UnexpectedRoll));
    }

    [TestMethod]
    public void BuyoutWithTooLittleCashLeavesThePlayerJailed()
    {
        var state = Create().State;
        state.Players[0] = state.Players[0] with { Jailed = true, Position = 10, Balance = 499 };
        var match = new ClassicMatch(Board, MatchOptions.Default, state);

        Assert.AreEqual("insufficient_funds", match.Act(0, MatchAction.JailBuyout, UnexpectedRoll));
        Assert.AreEqual(499, match.State.Players[0].Balance);
        Assert.IsTrue(match.State.Players[0].Jailed);
        Assert.AreEqual(MatchPhase.Roll, match.State.Phase);
    }

    [TestMethod]
    public void JournalKeepsTheDoubleAndTheReasonNoRentIsPaid()
    {
        var state = Create().State with { Properties = [new PropertyOwner(8, 1, Mortgaged: true)] };
        var match = new ClassicMatch(Board, MatchOptions.Default, state);

        Assert.IsNull(match.Act(0, MatchAction.Roll, () => new DiceRoll(4, 4)));
        var events = match.State.RecentEvents!;
        Assert.AreEqual(new MatchEvent("dice", 0, 0, 0, Dice: new DiceRoll(4, 4), ExtraRoll: true), events[0]);
        Assert.AreEqual(new MatchEvent("land_mortgaged", 0, 8, 0), events[^1]);
        Assert.AreEqual(1500, match.State.Players[0].Balance);
        Assert.AreEqual(1, match.State.RollNumber);
    }

    [TestMethod]
    public void ADoubleThatLandsInJailDoesNotPromiseAnotherRoll()
    {
        var match = Create();
        Assert.IsNull(match.Act(0, MatchAction.Roll, () => new DiceRoll(5, 5)));
        Assert.IsTrue(match.State.Players[0].Jailed);
        Assert.IsFalse(match.State.RecentEvents![0].ExtraRoll);
    }

    [TestMethod]
    public void ChatIsSavedWithTheMatchAndKeepsTheTurn()
    {
        var room = CreateRoom();
        Assert.IsNull(room.Start(1));
        Assert.IsGreaterThan(0L, room.Snapshot(1).Game!.StartedAt);
        Assert.AreEqual("not_in_room", room.SendMessage(99, "Outside"));
        Assert.AreEqual("invalid_room_message", room.SendMessage(1, "  "));
        Assert.AreEqual("invalid_room_message", room.SendMessage(1, new string('a', 241)));

        Assert.AreEqual("start", room.Snapshot(1).Game!.Phase);
        Assert.AreEqual("invalid_match_action", room.Play(1, room.Revision, MatchAction.Roll, Catalog, () => throw new AssertFailedException()));
        var startRevision = room.Revision;
        Assert.AreEqual("not_your_turn", room.Play(2, startRevision, MatchAction.Start, Catalog, () => throw new AssertFailedException()));
        Assert.IsNull(room.Play(1, startRevision, MatchAction.Start, Catalog, () => throw new AssertFailedException()));
        Assert.AreEqual("match_changed", room.Play(1, startRevision, MatchAction.Start, Catalog, () => throw new AssertFailedException()));
        Assert.IsNull(room.Play(1, room.Revision, MatchAction.Roll, Catalog, () => new DiceRoll(5, 6)));
        var revision = room.Revision;
        Assert.IsNull(room.SendMessage(2, " Удачи! "));
        Assert.AreEqual(revision + 1, room.Revision);
        var restored = JsonSerializer.Deserialize<MatchState>(JsonSerializer.Serialize(room.Game))!;
        Assert.AreEqual(new MatchEvent("chat", 1, 0, 0, "Удачи!"), restored.RecentEvents!.Last());
        Assert.AreEqual("roll", restored.LastEvent!.Kind);
        Assert.AreEqual(0, restored.TurnIndex);
        Assert.AreEqual(MatchPhase.Offer, restored.Phase);
    }

    [TestMethod]
    public void MatchClockStopsWhenTheWinnerIsDetermined()
    {
        var clock = new TestClock(new DateTimeOffset(2026, 12, 5, 12, 0, 0, TimeSpan.Zero));
        var room = CreateRoom(clock);
        Assert.IsNull(room.Start(1));
        var startedAt = clock.GetUtcNow().ToUnixTimeSeconds();
        clock.Now += TimeSpan.FromMinutes(4);

        Assert.IsNull(room.Play(1, room.Revision, MatchAction.Forfeit, Catalog,
            () => throw new AssertFailedException("Surrender must not roll dice.")));
        var finished = room.Snapshot(2).Game!;
        Assert.AreEqual(startedAt, finished.StartedAt);
        Assert.AreEqual(startedAt + 240, finished.FinishedAt);
        Assert.AreEqual("finished", finished.Phase);
    }

    private static ClassicMatch Create() => new(Board, MatchOptions.Default,
        ClassicMatch.Create([new(0, 0), new(1, 1)], MatchOptions.Default));

    private static DiceRoll UnexpectedRoll() => throw new AssertFailedException("This action must not roll dice.");

    private static Room CreateRoom(TimeProvider? clock = null) => new("TESTROOM", 1, "free", "city", "park", "compact",
        MatchOptions.Default, null, null, 0, [new(1, "Host", 0, true, true), new(2, "Guest", 1, true, true)], clock);

    private sealed class TestClock(DateTimeOffset initial) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = initial;
        public override DateTimeOffset GetUtcNow() => Now;
    }
}
