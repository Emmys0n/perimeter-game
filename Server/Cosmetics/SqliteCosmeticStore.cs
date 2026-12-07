namespace Perimeter.Server.Cosmetics;

internal interface ICosmeticStore
{
    CosmeticSelection Get(long accountId);
    void Save(long accountId, CosmeticSelection selection);
    HashSet<CosmeticItem> Inventory(long accountId);
    bool TryGrant(long accountId, int expectedOwnedCount, CosmeticItem item);
}

internal sealed class SqliteCosmeticStore(PerimeterDatabase database) : ICosmeticStore
{
    public CosmeticSelection Get(long accountId)
    {
        using var connection = database.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT dice_skin, cell_skin FROM account_cosmetics WHERE account_id = $account;";
        command.Parameters.AddWithValue("$account", accountId);
        using var reader = command.ExecuteReader();
        return reader.Read() ? new CosmeticSelection(reader.GetString(0), reader.GetString(1)) : CosmeticSelection.Default;
    }

    public void Save(long accountId, CosmeticSelection selection)
    {
        using var connection = database.Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO account_cosmetics (account_id, dice_skin, cell_skin) VALUES ($account, $dice, $cells)
            ON CONFLICT(account_id) DO UPDATE SET dice_skin = excluded.dice_skin, cell_skin = excluded.cell_skin;
            """;
        command.Parameters.AddWithValue("$account", accountId);
        command.Parameters.AddWithValue("$dice", selection.Dice);
        command.Parameters.AddWithValue("$cells", selection.Cells);
        command.ExecuteNonQuery();
    }

    public HashSet<CosmeticItem> Inventory(long accountId)
    {
        using var connection = database.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT category, skin_id FROM account_cosmetic_items WHERE account_id = $account;";
        command.Parameters.AddWithValue("$account", accountId);
        using var reader = command.ExecuteReader();
        var owned = new HashSet<CosmeticItem>();
        while (reader.Read()) owned.Add(new CosmeticItem(reader.GetString(0), reader.GetString(1)));
        return owned;
    }

    public bool TryGrant(long accountId, int expectedOwnedCount, CosmeticItem item)
    {
        using var connection = database.Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO account_cosmetic_items (account_id, category, skin_id)
            SELECT $account, $category, $skin
            WHERE (SELECT COUNT(*) FROM account_cosmetic_items WHERE account_id = $account) = $expected
            ON CONFLICT(account_id, category, skin_id) DO NOTHING;
            """;
        command.Parameters.AddWithValue("$account", accountId);
        command.Parameters.AddWithValue("$category", item.Category);
        command.Parameters.AddWithValue("$skin", item.Id);
        command.Parameters.AddWithValue("$expected", expectedOwnedCount);
        return command.ExecuteNonQuery() == 1;
    }
}
