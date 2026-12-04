using Microsoft.Data.Sqlite;

namespace Perimeter.Server.Accounts;

internal sealed class SqliteAccountStore(PerimeterDatabase database) : IAccountStore
{
    public bool TryRegister(string login, string loginKey, string passwordHash, SessionTicket session, long now)
    {
        using var connection = database.Open();
        using var transaction = connection.BeginTransaction();
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            INSERT INTO accounts (login, login_key, password_hash) VALUES ($login, $key, $hash)
            ON CONFLICT(login_key) DO NOTHING RETURNING id;
            """;
        command.Parameters.AddWithValue("$login", login);
        command.Parameters.AddWithValue("$key", loginKey);
        command.Parameters.AddWithValue("$hash", passwordHash);
        if (command.ExecuteScalar() is not long accountId)
            return false;

        InsertSession(connection, transaction, accountId, session, now);
        transaction.Commit();
        return true;
    }

    public StoredAccount? FindAccount(string loginKey)
    {
        using var connection = database.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT id, login, password_hash FROM accounts WHERE login_key = $key;";
        command.Parameters.AddWithValue("$key", loginKey);
        using var reader = command.ExecuteReader();
        return reader.Read() ? new StoredAccount(reader.GetInt64(0), reader.GetString(1), reader.GetString(2)) : null;
    }

    public void StartSession(long accountId, SessionTicket session, long now, string? updatedPasswordHash)
    {
        using var connection = database.Open();
        using var transaction = connection.BeginTransaction();
        if (updatedPasswordHash != null)
        {
            using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = "UPDATE accounts SET password_hash = $hash WHERE id = $id;";
            command.Parameters.AddWithValue("$hash", updatedPasswordHash);
            command.Parameters.AddWithValue("$id", accountId);
            command.ExecuteNonQuery();
        }

        InsertSession(connection, transaction, accountId, session, now);
        transaction.Commit();
    }

    public CurrentAccount? FindSession(string tokenHash, long now)
    {
        using var connection = database.Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT accounts.id, accounts.login FROM sessions JOIN accounts ON accounts.id = sessions.account_id
            WHERE sessions.token_hash = $hash AND sessions.expires_at > $now;
            """;
        command.Parameters.AddWithValue("$hash", tokenHash);
        command.Parameters.AddWithValue("$now", now);
        using var reader = command.ExecuteReader();
        return reader.Read() ? new CurrentAccount(reader.GetInt64(0), reader.GetString(1)) : null;
    }

    public void EndSession(string tokenHash)
    {
        using var connection = database.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM sessions WHERE token_hash = $hash;";
        command.Parameters.AddWithValue("$hash", tokenHash);
        command.ExecuteNonQuery();
    }

    public OnlineSnapshot? Heartbeat(string tokenHash, long now, long offlineBefore)
    {
        using var connection = database.Open();
        using var check = connection.CreateCommand();
        check.CommandText = "SELECT 1 FROM sessions WHERE token_hash = $hash AND expires_at > $now;";
        check.Parameters.AddWithValue("$hash", tokenHash);
        check.Parameters.AddWithValue("$now", now);
        if (check.ExecuteScalar() is null)
            return null;

        using var transaction = connection.BeginTransaction();
        using var mark = connection.CreateCommand();
        mark.Transaction = transaction;
        mark.CommandText = """
            UPDATE sessions SET last_seen_at = MAX(COALESCE(last_seen_at, $now), $now)
            WHERE token_hash = $hash AND expires_at > $now;
            """;
        mark.Parameters.AddWithValue("$hash", tokenHash);
        mark.Parameters.AddWithValue("$now", now);
        if (mark.ExecuteNonQuery() == 0)
            return null;

        using var list = connection.CreateCommand();
        list.Transaction = transaction;
        list.CommandText = """
            SELECT accounts.login, CASE WHEN rooms.started = 1 THEN 'game'
                                        WHEN room_members.active = 1 THEN 'room' ELSE 'lobby' END
            FROM sessions JOIN accounts ON accounts.id = sessions.account_id
            LEFT JOIN room_members ON room_members.account_id = accounts.id AND room_members.active = 1
            LEFT JOIN rooms ON rooms.code = room_members.room_code
            WHERE sessions.last_seen_at > $cutoff AND sessions.expires_at > $now
            GROUP BY accounts.id
            ORDER BY accounts.login_key;
            """;
        list.Parameters.AddWithValue("$now", now);
        list.Parameters.AddWithValue("$cutoff", offlineBefore);
        var players = new List<OnlinePlayer>();
        using (var reader = list.ExecuteReader())
        {
            while (reader.Read())
                players.Add(new OnlinePlayer(reader.GetString(0), reader.GetString(1)));
        }

        transaction.Commit();
        return new OnlineSnapshot(players.ToArray());
    }

    private static void InsertSession(SqliteConnection connection, SqliteTransaction transaction,
        long accountId, SessionTicket session, long now)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            DELETE FROM sessions WHERE expires_at <= $now;
            INSERT INTO sessions (token_hash, account_id, expires_at) VALUES ($hash, $id, $expires);
            """;
        command.Parameters.AddWithValue("$now", now);
        command.Parameters.AddWithValue("$hash", session.TokenHash);
        command.Parameters.AddWithValue("$id", accountId);
        command.Parameters.AddWithValue("$expires", session.ExpiresAt.ToUnixTimeMilliseconds());
        command.ExecuteNonQuery();
    }
}
