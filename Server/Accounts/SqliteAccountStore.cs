using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Options;

namespace Perimeter.Server.Accounts;

internal sealed class SqliteAccountStore : IAccountStore
{
    private readonly string connectionString;

    public SqliteAccountStore(IOptions<AccountOptions> options, IWebHostEnvironment environment)
    {
        var database = Path.GetFullPath(options.Value.DatabasePath, environment.ContentRootPath);
        Directory.CreateDirectory(Path.GetDirectoryName(database)!);
        connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = database,
            ForeignKeys = true,
            DefaultTimeout = 5
        }.ToString();

        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            PRAGMA journal_mode = WAL;
            CREATE TABLE IF NOT EXISTS accounts (
                id INTEGER PRIMARY KEY,
                login TEXT NOT NULL,
                login_key TEXT NOT NULL UNIQUE,
                password_hash TEXT NOT NULL
            );
            CREATE TABLE IF NOT EXISTS sessions (
                token_hash TEXT PRIMARY KEY NOT NULL,
                account_id INTEGER NOT NULL REFERENCES accounts(id) ON DELETE CASCADE,
                expires_at INTEGER NOT NULL,
                last_seen_at INTEGER
            );
            CREATE INDEX IF NOT EXISTS sessions_expiry ON sessions(expires_at);
            CREATE INDEX IF NOT EXISTS sessions_presence ON sessions(last_seen_at);
            """;
        command.ExecuteNonQuery();
    }

    public bool TryRegister(string login, string loginKey, string passwordHash, SessionTicket session, long now)
    {
        using var connection = Open();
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
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT id, login, password_hash FROM accounts WHERE login_key = $key;";
        command.Parameters.AddWithValue("$key", loginKey);
        using var reader = command.ExecuteReader();
        return reader.Read() ? new StoredAccount(reader.GetInt64(0), reader.GetString(1), reader.GetString(2)) : null;
    }

    public void StartSession(long accountId, SessionTicket session, long now, string? updatedPasswordHash)
    {
        using var connection = Open();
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
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT accounts.login FROM sessions JOIN accounts ON accounts.id = sessions.account_id
            WHERE sessions.token_hash = $hash AND sessions.expires_at > $now;
            """;
        command.Parameters.AddWithValue("$hash", tokenHash);
        command.Parameters.AddWithValue("$now", now);
        return command.ExecuteScalar() is string login ? new CurrentAccount(login) : null;
    }

    public void EndSession(string tokenHash)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM sessions WHERE token_hash = $hash;";
        command.Parameters.AddWithValue("$hash", tokenHash);
        command.ExecuteNonQuery();
    }

    public OnlineSnapshot? Heartbeat(string tokenHash, long now, long offlineBefore)
    {
        using var connection = Open();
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
            SELECT accounts.login FROM sessions JOIN accounts ON accounts.id = sessions.account_id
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
                players.Add(new OnlinePlayer(reader.GetString(0), "lobby"));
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

    private SqliteConnection Open()
    {
        var connection = new SqliteConnection(connectionString);
        try
        {
            connection.Open();
            return connection;
        }
        catch
        {
            connection.Dispose();
            throw;
        }
    }
}
