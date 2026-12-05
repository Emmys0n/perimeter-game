namespace Perimeter.Server.Cosmetics;

internal interface ICosmeticStore
{
    CosmeticSelection Get(long accountId);
    void Save(long accountId, CosmeticSelection selection);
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
}
