using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Options;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Perimeter.Server.Accounts;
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
    [DataRow(0, 0, "common", "lada")]
    [DataRow(59, 5, "common", "youtube")]
    [DataRow(60, 0, "discussed", "tri-korochki")]
    [DataRow(84, 3, "discussed", "starik-khinkalych")]
    [DataRow(85, 0, "excellent", "kinopoisk")]
    [DataRow(94, 1, "excellent", "yandex")]
    [DataRow(95, 0, "legendary", "chizhik")]
    [DataRow(99, 0, "legendary", "chizhik")]
    public void StarterBoxChoosesRarityBeforeCard(int ticket, int cardIndex, string rarity, string id)
    {
        var catalog = new CosmeticCatalog();
        var remaining = catalog.StarterRewards.ToArray();
        var rolls = new Queue<int>([ticket, cardIndex]);
        var card = CosmeticService.DrawReward(remaining, catalog, _ => rolls.Dequeue());

        Assert.AreEqual(rarity, card.Rarity);
        Assert.AreEqual(id, card.Id);
    }

    [TestMethod]
    public void StarterBoxOnlyRollsAmongRaritiesWithUnownedCards()
    {
        var catalog = new CosmeticCatalog();
        var remaining = catalog.StarterRewards.Where(card => card.Rarity is "discussed" or "legendary").ToArray();
        var limits = new List<int>();
        var card = CosmeticService.DrawReward(remaining, catalog, limit =>
        {
            limits.Add(limit);
            return limit - 1;
        });

        CollectionAssert.AreEqual(new[] { 30, 1 }, limits);
        Assert.AreEqual("legendary", card.Rarity);
    }

    [TestMethod]
    public void StarterBoxesUnlockUniqueItemsAndPreservePreviouslyEquippedStyles()
    {
        using var fixture = new CosmeticDatabase();
        var catalog = new CosmeticCatalog();
        var host = new CurrentAccount(1, "Host");
        var guest = new CurrentAccount(2, "Guest");
        var legacySelection = new CosmeticSelection("jade", "brass");
        new SqliteCosmeticStore(fixture.Database).Save(host.Id, legacySelection);

        var store = new SqliteCosmeticStore(fixture.Reopen());
        var service = new CosmeticService(store, catalog);
        var profile = service.Read(host);
        Assert.AreEqual(legacySelection, profile.Selection);
        CollectionAssert.Contains(profile.Inventory, new CosmeticCard(CosmeticItem.Cells, "brass", "common"));
        Assert.AreEqual(13, profile.StarterBoxes);

        var locked = new CosmeticSelection("jade", "chizhik");
        Assert.AreEqual("cosmetic_locked", service.Equip(host.Id, locked));
        Assert.AreEqual(legacySelection, store.Get(host.Id));
        var rewards = new HashSet<CosmeticItem>();
        while (profile.StarterBoxes > 0)
        {
            var count = profile.StarterBoxes;
            var (opened, error) = service.OpenStarterBox(host, count);
            Assert.IsNull(error);
            Assert.IsNotNull(opened);
            Assert.IsNotNull(opened.Reward);
            Assert.IsFalse(profile.Inventory.Contains(opened.Reward));
            Assert.IsTrue(rewards.Add(opened.Reward.Key()));
            Assert.AreEqual(count - 1, opened.StarterBoxes);
            profile = opened;
        }

        Assert.AreEqual("no_starter_boxes", service.OpenStarterBox(host, 0).Error);
        CollectionAssert.AreEquivalent(catalog.StarterRewards.Select(card => card.Key()).ToArray(), rewards.ToArray());
        Assert.IsNull(service.Equip(host.Id, locked));
        Assert.AreEqual("cosmetic_locked", service.Equip(guest.Id, locked));
        Assert.AreEqual(13, service.Read(guest).StarterBoxes);

        var restored = new CosmeticService(new SqliteCosmeticStore(fixture.Reopen()), catalog).Read(host);
        Assert.AreEqual(0, restored.StarterBoxes);
        Assert.AreEqual(locked, restored.Selection);
        CollectionAssert.AreEquivalent(profile.Inventory, restored.Inventory);
    }

    [TestMethod]
    public async Task SimultaneousRequestsAndRetriesSpendOnlyOneStarterBox()
    {
        using var fixture = new CosmeticDatabase();
        var account = new CurrentAccount(1, "Host");
        var service = new CosmeticService(new SqliteCosmeticStore(fixture.Database), new CosmeticCatalog());
        var count = service.Read(account).StarterBoxes;
        var results = await Task.WhenAll(
            Task.Run(() => service.OpenStarterBox(account, count)),
            Task.Run(() => service.OpenStarterBox(account, count)));

        Assert.HasCount(1, results.Where(result => result.Profile != null));
        Assert.HasCount(1, results.Where(result => result.Error == "inventory_changed"));
        Assert.AreEqual("inventory_changed", service.OpenStarterBox(account, count).Error);
        Assert.AreEqual(count - 1, service.Read(account).StarterBoxes);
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

    private sealed class CosmeticDatabase : IDisposable
    {
        private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory("perimeter-cosmetics-");
        private readonly IWebHostEnvironment environment;
        public PerimeterDatabase Database { get; }

        public CosmeticDatabase()
        {
            environment = WebApplication.CreateSlimBuilder(new WebApplicationOptions
            {
                ContentRootPath = directory.FullName
            }).Environment;
            Database = Reopen();
            using var connection = Database.Open();
            using var command = connection.CreateCommand();
            command.CommandText = """
                INSERT INTO accounts (id, login, login_key, password_hash) VALUES
                    (1, 'Host', 'host', 'unused'), (2, 'Guest', 'guest', 'unused');
                """;
            command.ExecuteNonQuery();
        }

        public PerimeterDatabase Reopen() =>
            new(Options.Create(new AccountOptions { DatabasePath = "test.db" }), environment);

        public void Dispose()
        {
            using (var connection = Database.Open()) SqliteConnection.ClearPool(connection);
            foreach (var file in directory.EnumerateFiles()) file.Delete();
            directory.Delete();
        }
    }
}
