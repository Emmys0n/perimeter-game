using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Perimeter.Server.Matches;
using Perimeter.Server.Rooms;

namespace Perimeter.Server.Tests;

[TestClass]
public sealed class PerimeterBoardTests
{
    private static readonly BoardRulesCatalog Catalog = new();
    private static readonly IReadOnlyList<TileRule> Board = Catalog.Get(new MatchConfiguration("perimeter", 41, MatchConfiguration.PerimeterSplitVersion));

    [TestMethod]
    public void NewRoomsUseTheReleaseCornerAndSavedClassicBoardsStillLoad()
    {
        var room = new Room("TESTROOM", 1, "free", "city", "park", "compact", MatchOptions.Default,
            null, null, 0, [new(1, "Host", 0, true, true), new(2, "Guest", 1, true, true)]);
        Assert.AreEqual(40, room.Snapshot(1).CellCount);
        Assert.IsNull(room.Start(1));
        Assert.AreEqual(MatchConfiguration.Perimeter, room.Match);
        var current = Catalog.Get(MatchConfiguration.Perimeter);
        Assert.AreEqual("detention-release", current[10].EffectId);
        Assert.AreEqual("market-vk", current[11].Id);
        Assert.HasCount(41, Board);
        Assert.AreEqual("start", Board[0].EffectId);
        Assert.AreEqual("detention", Board[10].EffectId);
        Assert.AreEqual("corner-rest", Board[11].EffectId);
        Assert.AreEqual("wave", Board[12].Id);
        Assert.AreEqual("room-corner", Board[21].EffectId);
        Assert.AreEqual("send-to-penalty", Board[31].EffectId);
        Assert.HasCount(32, Catalog.Get(new MatchConfiguration("compact", 32, MatchConfiguration.ClassicVersion)));
        Assert.HasCount(48, Catalog.Get(new MatchConfiguration("large", 48, MatchConfiguration.ClassicVersion)));
    }

    [TestMethod]
    public void PassingTheRocketPaysOnceEvenWhenRouletteIsConfigured()
    {
        var match = Create(38, "roulette");
        Assert.IsNull(match.Act(0, MatchAction.Roll, Three));
        Assert.AreEqual(0, match.State.Players[0].Position);
        Assert.AreEqual(1700, match.State.Players[0].Balance);
        Assert.AreEqual(MatchPhase.End, match.State.Phase);
    }

    [TestMethod]
    [DataRow(4, 5, 9, false, "offer")]
    [DataRow(4, 6, 10, true, "roll")]
    [DataRow(5, 6, 11, false, "end")]
    public void FirstRollCountsJailAndRestAsSeparatePositions(int first, int second, int position, bool jailed, string phase)
    {
        var match = Create(0);
        Assert.IsNull(match.Act(0, MatchAction.Roll, () => new DiceRoll(first, second)));
        Assert.AreEqual(position, match.State.Players[0].Position);
        Assert.AreEqual(jailed, match.State.Players[0].Jailed);
        Assert.AreEqual(phase, match.State.Phase.ToString().ToLowerInvariant());
    }

    [TestMethod]
    public void WaveFollowsRestAndPoliceEndsTheTurnInJail()
    {
        var wave = Create(9);
        Assert.IsNull(wave.Act(0, MatchAction.Roll, Three));
        Assert.AreEqual(12, wave.State.Players[0].Position);
        Assert.AreEqual(MatchPhase.Offer, wave.State.Phase);
        Assert.IsFalse(wave.State.Players[0].Jailed);

        var detained = Create(28);
        Assert.IsNull(detained.Act(0, MatchAction.Roll, Three));
        Assert.AreEqual(10, detained.State.Players[0].Position);
        Assert.IsTrue(detained.State.Players[0].Jailed);
        Assert.AreEqual(1, detained.State.TurnIndex);
        Assert.AreEqual(1500, detained.State.Players[0].Balance);
    }

    [TestMethod]
    public void SavedEventBoardsStillReachWaveAfterElevenSteps()
    {
        var configuration = new MatchConfiguration("perimeter", 40, MatchConfiguration.PerimeterEventsVersion);
        var match = new ClassicMatch(Catalog.Get(configuration), MatchOptions.Default,
            ClassicMatch.Create([new(0, 0), new(1, 1)], MatchOptions.Default));

        Assert.IsNull(match.Act(0, MatchAction.Roll, () => new DiceRoll(5, 6)));
        Assert.AreEqual("wave", Catalog.Get(configuration)[match.State.Players[0].Position].Id);
        Assert.AreEqual(MatchPhase.Offer, match.State.Phase);
    }

    [TestMethod]
    public void SelectedCornerIsSeparateFromStartAndTeleportCanReachTheRocket()
    {
        var roulette = Create(18, "roulette");
        Assert.IsNull(roulette.Act(0, MatchAction.Roll, Three));
        Assert.AreEqual(21, roulette.State.Players[0].Position);
        Assert.AreEqual(MatchPhase.Roulette, roulette.State.Phase);

        var teleport = Create(18, "teleport");
        Assert.IsNull(teleport.Act(0, MatchAction.Roll, Three));
        Assert.AreEqual(0, teleport.State.Players[0].Position);
        Assert.AreEqual(1500, teleport.State.Players[0].Balance);

        var toPolice = Create(18, "teleport", outcome: 30);
        Assert.IsNull(toPolice.Act(0, MatchAction.Roll, Three));
        Assert.AreEqual(10, toPolice.State.Players[0].Position);
        Assert.IsTrue(toPolice.State.Players[0].Jailed);
    }

    [TestMethod]
    [DataRow("park", 1500, 95)]
    [DataRow("jackpot", 1595, 0)]
    public void ParkAndCasinoUseTheSelectedCorner(string corner, int balance, int jackpot)
    {
        var match = Create(18, corner, jackpot: 95);
        Assert.IsNull(match.Act(0, MatchAction.Roll, Three));
        Assert.AreEqual(21, match.State.Players[0].Position);
        Assert.AreEqual(balance, match.State.Players[0].Balance);
        Assert.AreEqual(jackpot, match.State.Jackpot);
        Assert.AreEqual(MatchPhase.End, match.State.Phase);
    }

    [TestMethod]
    public void ABranchRequiresIndividualOwnershipOfTheEntireGroup()
    {
        var partial = Create(0, properties: [new(6, 0), new(8, 0)]);
        Assert.AreEqual("branch_group_required", partial.Act(0, MatchAction.Improve, UnexpectedRoll, 6));

        var mixed = Create(0, properties: [new(6, 0), new(8, 0), new(9, 1)], ally: true);
        Assert.AreEqual("branch_group_required", mixed.Act(0, MatchAction.Improve, UnexpectedRoll, 6));
        Assert.AreEqual("not_your_turn", mixed.Act(1, MatchAction.Improve, UnexpectedRoll, 9));
        Assert.AreEqual(1500, mixed.State.Players[0].Balance);
    }

    [TestMethod]
    public void FiveBranchLevelsRaiseWorthAndRentWithoutOvercharging()
    {
        var match = Create(0, properties: [new(6, 0), new(8, 0), new(9, 0)]);
        for (var level = 1; level <= 5; level++)
        {
            Assert.IsNull(match.Act(0, MatchAction.Improve, UnexpectedRoll, 6));
            Assert.AreEqual(level, match.State.Properties[0].Level);
            Assert.AreEqual(1500 - Board[6].BranchCost * level, match.State.Players[0].Balance);
        }
        Assert.AreEqual("branch_limit", match.Act(0, MatchAction.Improve, UnexpectedRoll, 6));
        Assert.AreEqual(1200, match.State.Players[0].Balance);
        Assert.AreEqual(420, Board[6].ValueAtLevel(5));
        var resumed = JsonSerializer.Deserialize<MatchState>(JsonSerializer.Serialize(match.State))!;
        resumed.Players[1] = resumed.Players[1] with { Position = 3 };
        var landing = new ClassicMatch(Board, MatchOptions.Default, resumed with { TurnIndex = 1 });
        Assert.IsNull(landing.Act(1, MatchAction.Roll, Three));
        Assert.AreEqual(160, landing.State.LastEvent!.Amount);
        Assert.AreEqual(1340, landing.State.Players[1].Balance);
        Assert.AreEqual(1360, landing.State.Players[0].Balance);
    }

    [TestMethod]
    public void MortgagedBranchesKeepTheirLevelAndCollectZeroRent()
    {
        var match = Create(0, properties: [new(6, 0, true, 4), new(8, 0), new(9, 0)]);
        Assert.AreEqual("invalid_branch", match.Act(0, MatchAction.Improve, UnexpectedRoll, 6));
        match.State.Players[1] = match.State.Players[1] with { Position = 3 };
        var landing = new ClassicMatch(Board, MatchOptions.Default, match.State with { TurnIndex = 1 });
        Assert.IsNull(landing.Act(1, MatchAction.Roll, Three));
        Assert.AreEqual(1500, landing.State.Players[1].Balance);
        Assert.AreEqual(4, landing.State.Properties[0].Level);
    }

    [TestMethod]
    public void TransferKeepsBranchesButBreaksTheSellersRightToContinueConstruction()
    {
        var match = Create(0, properties: [new(6, 0, Level: 2), new(8, 0), new(9, 0)]);
        Assert.IsNull(match.ProposeTrade(0, 1, new TradeSide(0, [6]), new TradeSide(100, [])));
        Assert.IsNull(match.ResolveTrade(1, match.State.Trades!.Single().Id, true));
        Assert.AreEqual(new PropertyOwner(6, 1, Level: 2), match.State.Properties[0]);
        Assert.AreEqual("branch_group_required", match.Act(0, MatchAction.Improve, UnexpectedRoll, 8));
    }

    private static ClassicMatch Create(int start, string corner = "park", PropertyOwner[]? properties = null, bool ally = false,
        int outcome = 0, int jackpot = 0)
    {
        var state = ClassicMatch.Create([new(0, 0), new(1, ally ? 0 : 1)], MatchOptions.Default);
        state.Players[0] = state.Players[0] with { Position = start };
        return new ClassicMatch(Board, MatchOptions.Default,
            state with { Properties = properties ?? [], Jackpot = jackpot }, corner, _ => outcome);
    }

    private static DiceRoll Three() => new(1, 2);
    private static DiceRoll UnexpectedRoll() => throw new AssertFailedException("This action must not roll dice.");
}
