using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Perimeter.Server.Cosmetics;
using Perimeter.Server.Matches;
using Perimeter.Server.Rooms;

namespace Perimeter.Server.Tests;

[TestClass]
public sealed class CosmeticTests
{
    [TestMethod]
    public void CatalogAcceptsOnlyStylesFromTheCorrectCategory()
    {
        var catalog = new CosmeticCatalog();
        Assert.IsTrue(catalog.Contains(CosmeticSelection.Default));
        Assert.IsTrue(catalog.Contains(new CosmeticSelection("jade", "brass")));
        Assert.IsFalse(catalog.Contains(new CosmeticSelection("brass", "jade")));
        Assert.IsFalse(catalog.Contains(new CosmeticSelection("missing", "classic")));
    }

    [TestMethod]
    public void MatchKeepsStartingCosmeticsAfterAccountPreferencesChange()
    {
        var jade = new CosmeticSelection("jade", "brass");
        RoomMember[] members = [new(1, "Host", 0, true, true, jade), new(2, "Guest", 1, true, true)];
        var room = new Room("TESTROOM", 1, "free", "city", "park", "compact", MatchOptions.Default,
            null, null, 0, members);

        Assert.IsNull(room.Start(1));
        Assert.AreEqual(jade, room.Snapshot(2).Game!.Players[0].Skins);
        Assert.AreEqual(CosmeticSelection.Default, room.Snapshot(2).Game!.Players[1].Skins);
        var saved = JsonSerializer.Deserialize<MatchState>(JsonSerializer.Serialize(room.Game));
        members[0] = members[0] with { Skins = new CosmeticSelection("ember", "signal") };
        var restored = new Room(room.Code, 1, "free", "city", "park", "compact", MatchOptions.Default,
            room.Match, saved, room.Revision, members);

        Assert.AreEqual(jade, restored.Snapshot(2).Game!.Players[0].Skins);
    }

    [TestMethod]
    public void RollKeepsItsAuthorWhenSecondDoubleIsConfirmedAndPlayerEndsTheTurn()
    {
        var boards = new BoardRulesCatalog();
        var members = new[] { new RoomMember(1, "Host", 0, true, true), new RoomMember(2, "Guest", 1, true, true) };
        var room = new Room("TESTROOM", 1, "free", "city", "park", "compact", MatchOptions.Default,
            null, null, 0, members);
        Assert.IsNull(room.Start(1));
        Assert.IsNull(room.Play(1, room.Revision, MatchAction.Start, boards, () => throw new AssertFailedException()));
        Assert.IsNull(room.Play(1, room.Revision, MatchAction.Roll, boards, () => new DiceRoll(3, 3)));
        Assert.IsNull(room.Play(1, room.Revision, MatchAction.Buy, boards, () => throw new AssertFailedException()));
        Assert.IsNull(room.Play(1, room.Revision, MatchAction.Roll, boards, () => new DiceRoll(1, 1)));
        var pending = room.Snapshot(2).Game!;
        Assert.AreEqual("jail_double", pending.PendingEvent!.Kind);
        Assert.AreEqual(0, pending.TurnSeat);
        Assert.IsNull(room.Play(1, room.Revision, MatchAction.ConfirmEvent, boards, () => throw new AssertFailedException()));
        Assert.AreEqual("end", room.Snapshot(2).Game!.Phase);
        Assert.IsNull(room.Play(1, room.Revision, MatchAction.End, boards, () => throw new AssertFailedException()));
        var game = room.Snapshot(2).Game!;
        Assert.AreEqual(0, game.LastRollSeat);
        Assert.AreEqual(1, game.TurnSeat);
    }
}
