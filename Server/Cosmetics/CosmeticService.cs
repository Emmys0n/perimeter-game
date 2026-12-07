using System.Security.Cryptography;
using Perimeter.Server.Accounts;

namespace Perimeter.Server.Cosmetics;

internal sealed record CosmeticProfile(string Login, CosmeticSelection Selection, CosmeticItem[] Inventory,
    int StarterBoxes, CosmeticItem? Reward);

internal sealed class CosmeticService(ICosmeticStore store, ICosmeticCatalog catalog)
{
    public CosmeticProfile Read(CurrentAccount account) => Profile(account, store.Inventory(account.Id));

    public string? Equip(long accountId, CosmeticSelection selection)
    {
        if (!catalog.Contains(selection)) return "invalid_cosmetics";

        var owned = store.Inventory(accountId);
        bool Owns(string category, string id) => id == CosmeticSelection.DefaultId || owned.Contains(new(category, id));
        if (!Owns(CosmeticItem.Dice, selection.Dice) || !Owns(CosmeticItem.Cells, selection.Cells))
            return "cosmetic_locked";

        store.Save(accountId, selection);
        return null;
    }

    public (CosmeticProfile? Profile, string? Error) OpenStarterBox(CurrentAccount account, int expectedBoxes)
    {
        var owned = store.Inventory(account.Id);
        var remaining = catalog.Rewards.Where(item => !owned.Contains(item)).ToArray();
        if (expectedBoxes != remaining.Length) return (null, "inventory_changed");
        if (remaining.Length == 0) return (null, "no_starter_boxes");

        var reward = remaining[RandomNumberGenerator.GetInt32(remaining.Length)];
        // Each unowned reward represents one starter box, so one atomic grant also consumes the box.
        if (!store.TryGrant(account.Id, owned.Count, reward)) return (null, "inventory_changed");
        owned.Add(reward);
        return (Profile(account, owned, reward), null);
    }

    private CosmeticProfile Profile(CurrentAccount account, HashSet<CosmeticItem> owned, CosmeticItem? reward = null)
    {
        var collected = catalog.Rewards.Where(owned.Contains).ToArray();
        CosmeticItem[] inventory =
        [
            new(CosmeticItem.Dice, CosmeticSelection.DefaultId),
            new(CosmeticItem.Cells, CosmeticSelection.DefaultId),
            .. collected
        ];
        return new(account.Login, store.Get(account.Id), inventory, catalog.Rewards.Count - collected.Length, reward);
    }
}
