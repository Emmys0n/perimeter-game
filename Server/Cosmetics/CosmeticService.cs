using System.Security.Cryptography;
using Perimeter.Server.Accounts;

namespace Perimeter.Server.Cosmetics;

internal sealed record CosmeticProfile(string Login, CosmeticSelection Selection, CosmeticCard[] Inventory,
    int StarterBoxes, CosmeticCard? Reward);

internal sealed class CosmeticService(ICosmeticStore store, ICosmeticCatalog catalog)
{
    public CosmeticProfile Read(CurrentAccount account) => Profile(account, store.Inventory(account.Id));

    public string? Equip(long accountId, CosmeticSelection selection)
    {
        if (!catalog.Contains(selection)) return "invalid_cosmetics";

        var owned = store.Inventory(accountId);
        if (!Owns(owned, new(CosmeticItem.Dice, selection.Dice)) ||
            !Owns(owned, new(CosmeticItem.Cells, selection.Cells)))
            return "cosmetic_locked";

        store.Save(accountId, selection);
        return null;
    }

    public (CosmeticProfile? Profile, string? Error) OpenStarterBox(CurrentAccount account, int expectedBoxes)
    {
        var owned = store.Inventory(account.Id);
        var remaining = catalog.StarterRewards.Where(card => !owned.Contains(card.Key())).ToArray();
        if (expectedBoxes != remaining.Length) return (null, "inventory_changed");
        if (remaining.Length == 0) return (null, "no_starter_boxes");

        var reward = DrawReward(remaining, catalog, RandomNumberGenerator.GetInt32);
        var item = reward.Key();
        // Each unowned reward represents one starter box, so one atomic grant also consumes the box.
        if (!store.TryGrant(account.Id, owned.Count, item)) return (null, "inventory_changed");
        owned.Add(item);
        return (Profile(account, owned, reward), null);
    }

    internal static CosmeticCard DrawReward(CosmeticCard[] remaining, ICosmeticCatalog catalog, Func<int, int> roll)
    {
        var tiers = remaining.GroupBy(card => card.Rarity)
            .Select(group => (Cards: group.ToArray(), Weight: catalog.RarityWeight(group.Key)))
            .OrderByDescending(tier => tier.Weight).ToArray();
        var ticket = roll(tiers.Sum(tier => tier.Weight));
        foreach (var (cards, weight) in tiers)
        {
            if (ticket < weight) return cards[roll(cards.Length)];
            ticket -= weight;
        }
        throw new InvalidOperationException("The reward roll is outside the available tier weights.");
    }

    private CosmeticProfile Profile(CurrentAccount account, HashSet<CosmeticItem> owned, CosmeticCard? reward = null)
    {
        var inventory = catalog.Cards.Where(card => Owns(owned, card.Key())).ToArray();
        var starterBoxes = catalog.StarterRewards.Count(card => !owned.Contains(card.Key()));
        return new(account.Login, store.Get(account.Id), inventory, starterBoxes, reward);
    }

    private static bool Owns(HashSet<CosmeticItem> owned, CosmeticItem item) =>
        item.Id == CosmeticSelection.DefaultId || owned.Contains(item);
}
