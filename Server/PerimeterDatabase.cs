using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Options;
using Perimeter.Server.Accounts;
using Perimeter.Server.Rooms;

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
            CREATE TABLE IF NOT EXISTS account_cosmetics (
                account_id INTEGER PRIMARY KEY REFERENCES accounts(id) ON DELETE CASCADE,
                dice_skin TEXT NOT NULL,
                cell_skin TEXT NOT NULL
            );
            CREATE TABLE IF NOT EXISTS account_cosmetic_items (
                account_id INTEGER NOT NULL REFERENCES accounts(id) ON DELETE CASCADE,
                category TEXT NOT NULL CHECK (category IN ('dice', 'cells')),
                skin_id TEXT NOT NULL,
                PRIMARY KEY (account_id, category, skin_id)
            );
            INSERT OR IGNORE INTO account_cosmetic_items (account_id, category, skin_id)
                SELECT account_id, 'dice', dice_skin FROM account_cosmetics WHERE dice_skin <> 'classic';
            INSERT OR IGNORE INTO account_cosmetic_items (account_id, category, skin_id)
                SELECT account_id, 'cells', cell_skin FROM account_cosmetics WHERE cell_skin <> 'classic';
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
        MigrateMatchConfigurations(connection);
    }

    private static void MigrateMatchConfigurations(SqliteConnection connection)
    {
        using var transaction = connection.BeginTransaction();
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "PRAGMA table_info(rooms);";
        var columns = new HashSet<string>(StringComparer.Ordinal);
        using (var reader = command.ExecuteReader())
            while (reader.Read()) columns.Add(reader.GetString(1));

        foreach (var (name, type) in new[] {
            ("match_layout", "TEXT"), ("match_cells", "INTEGER"), ("ruleset_version", "TEXT"),
            ("layout_preference", "TEXT NOT NULL DEFAULT 'auto'"), ("game_options", "TEXT"), ("game_state", "TEXT")
        })
        {
            if (columns.Contains(name)) continue;
            command.CommandText = $"ALTER TABLE rooms ADD COLUMN {name} {type};";
            command.ExecuteNonQuery();
        }

        // Older versions stored started and the roster, so reconstruct their original board selection.
        command.CommandText = """
            WITH legacy_matches AS (
                SELECT code,
                    mode IN ('pairs-3', 'pairs-4', 'pairs-5', 'triples-2', 'triples-3')
                    OR (mode = 'free' AND
                        (SELECT COUNT(*) FROM room_members WHERE room_code = rooms.code) >= 6) AS large
                FROM rooms WHERE started = 1 AND match_layout IS NULL
            )
            UPDATE rooms SET match_layout = CASE WHEN legacy_matches.large THEN 'large' ELSE 'compact' END,
                match_cells = CASE WHEN legacy_matches.large THEN 48 ELSE 32 END, ruleset_version = $ruleset
            FROM legacy_matches WHERE rooms.code = legacy_matches.code;
            """;
        command.Parameters.AddWithValue("$ruleset", MatchConfiguration.ClassicVersion);
        command.ExecuteNonQuery();
        transaction.Commit();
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
