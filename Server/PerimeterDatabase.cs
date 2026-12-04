using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Options;
using Perimeter.Server.Accounts;

namespace Perimeter.Server;

internal sealed class PerimeterDatabase
{
    private readonly string connectionString;

    public PerimeterDatabase(IOptions<AccountOptions> options, IWebHostEnvironment environment)
    {
        var path = Path.GetFullPath(options.Value.DatabasePath, environment.ContentRootPath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = path,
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
            CREATE TABLE IF NOT EXISTS rooms (
                code TEXT PRIMARY KEY NOT NULL,
                host_id INTEGER NOT NULL REFERENCES accounts(id),
                mode TEXT NOT NULL,
                theme TEXT NOT NULL,
                corner TEXT NOT NULL,
                started INTEGER NOT NULL,
                revision INTEGER NOT NULL
            );
            CREATE TABLE IF NOT EXISTS room_members (
                room_code TEXT NOT NULL REFERENCES rooms(code) ON DELETE CASCADE,
                account_id INTEGER NOT NULL REFERENCES accounts(id),
                seat INTEGER,
                ready INTEGER NOT NULL,
                active INTEGER NOT NULL,
                PRIMARY KEY (room_code, account_id),
                UNIQUE (room_code, seat)
            );
            CREATE UNIQUE INDEX IF NOT EXISTS current_room_per_account ON room_members(account_id) WHERE active = 1;
            """;
        command.ExecuteNonQuery();
    }

    public SqliteConnection Open()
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
