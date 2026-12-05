using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using Perimeter.Server.Accounts;
using Perimeter.Server.Cosmetics;
using Perimeter.Server.Matches;

namespace Perimeter.Server.Rooms;

internal sealed class SqliteRoomStore(PerimeterDatabase database, IBoardRulesCatalog boards, TimeProvider? clock = null) : IRoomStore
{
    private const string Alphabet = "23456789ABCDEFGHJKLMNPQRSTUVWXYZ";

    public RoomResult Current(CurrentAccount account)
    {
        using var connection = database.Open();
        using var transaction = connection.BeginTransaction(deferred: true);
        var code = FindCurrentCode(connection, transaction, account.Id);
        var room = code == null ? null : ReadRoom(connection, transaction, code);
        return new RoomResult(room?.Snapshot(account.Id, boards));
    }

    public RoomResult Create(CurrentAccount account)
    {
        using var connection = database.Open();
        using var transaction = connection.BeginTransaction();
        if (FindCurrentCode(connection, transaction, account.Id) != null) return new RoomResult(Error: "already_in_room");

        for (var attempt = 0; attempt < 8; attempt++)
        {
            var room = Room.Create(RandomNumberGenerator.GetString(Alphabet, Room.CodeLength), account);
            if (!TryInsert(connection, transaction, room)) continue;
            SaveMembers(connection, transaction, room);
            transaction.Commit();
            return new RoomResult(room.Snapshot(account.Id, boards));
        }

        throw new InvalidOperationException("Could not generate a unique room code.");
    }

    public RoomResult Join(CurrentAccount account, string code)
    {
        using var connection = database.Open();
        using var transaction = connection.BeginTransaction();
        var active = FindCurrentCode(connection, transaction, account.Id);
        if (active != null && active != code) return new RoomResult(Error: "already_in_room");
        var room = ReadRoom(connection, transaction, code);
        return room == null ? new RoomResult(Error: "room_not_found")
            : Change(connection, transaction, account, room, current => current.Join(account), false);
    }

    public RoomResult Apply(CurrentAccount account, string? expectedCode, Func<Room, string?> change, bool leaving = false)
    {
        using var connection = database.Open();
        using var transaction = connection.BeginTransaction();
        var code = FindCurrentCode(connection, transaction, account.Id);
        if (code == null) return new RoomResult(Error: leaving ? null : "not_in_room");
        if (code != expectedCode) return new RoomResult(Error: "room_changed");
        var room = ReadRoom(connection, transaction, code)!;
        return Change(connection, transaction, account, room, change, leaving);
    }

    private RoomResult Change(SqliteConnection connection, SqliteTransaction transaction, CurrentAccount account,
        Room room, Func<Room, string?> change, bool leaving)
    {
        var revision = room.Revision;
        var members = room.Members.ToArray();
        var error = change(room);
        if (error != null) return new RoomResult(Error: error);
        if (revision != room.Revision)
        {
            using var command = RoomCommand(connection, transaction, room, """
                UPDATE rooms SET mode = $mode, theme = $theme, corner = $corner, started = $started, revision = $revision,
                    match_layout = $layout, match_cells = $cells, ruleset_version = $ruleset, layout_preference = $preference,
                    game_options = $options, game_state = $game
                WHERE code = $code;
                """);
            command.ExecuteNonQuery();
            if (!members.SequenceEqual(room.Members))
                SaveMembers(connection, transaction, room);
        }

        transaction.Commit();
        return leaving ? new RoomResult() : new RoomResult(room.Snapshot(account.Id, boards));
    }

    private static string? FindCurrentCode(SqliteConnection connection, SqliteTransaction transaction, long accountId)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "SELECT room_code FROM room_members WHERE account_id = $id AND active = 1;";
        command.Parameters.AddWithValue("$id", accountId);
        return command.ExecuteScalar() as string;
    }

    private Room? ReadRoom(SqliteConnection connection, SqliteTransaction transaction, string code)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            SELECT host_id, mode, theme, corner, started, revision, match_layout, match_cells, ruleset_version, layout_preference,
                game_options, game_state
            FROM rooms WHERE code = $code;
            SELECT room_members.account_id, accounts.login, seat, ready, active, dice_skin, cell_skin
            FROM room_members JOIN accounts ON accounts.id = room_members.account_id
            LEFT JOIN account_cosmetics ON account_cosmetics.account_id = room_members.account_id
            WHERE room_code = $code ORDER BY room_members.rowid;
            """;
        command.Parameters.AddWithValue("$code", code);
        using var reader = command.ExecuteReader();
        if (!reader.Read()) return null;

        var host = reader.GetInt64(0);
        var mode = reader.GetString(1);
        var theme = reader.GetString(2);
        var corner = reader.GetString(3);
        var started = reader.GetBoolean(4);
        var revision = reader.GetInt32(5);
        var match = started ? new MatchConfiguration(reader.GetString(6), reader.GetInt32(7), reader.GetString(8)) : null;
        var layoutPreference = reader.GetString(9);
        var economy = reader.IsDBNull(10) ? MatchOptions.Default : JsonSerializer.Deserialize<MatchOptions>(reader.GetString(10))!;
        var game = reader.IsDBNull(11) ? null : JsonSerializer.Deserialize<MatchState>(reader.GetString(11));
        var members = new List<RoomMember>();
        reader.NextResult();
        while (reader.Read())
        {
            members.Add(new RoomMember(reader.GetInt64(0), reader.GetString(1), reader.IsDBNull(2) ? null : reader.GetInt32(2),
                reader.GetBoolean(3), reader.GetBoolean(4),
                reader.IsDBNull(5) ? null : new CosmeticSelection(reader.GetString(5), reader.GetString(6))));
        }

        return new Room(code, host, mode, theme, corner, layoutPreference, economy, match, game, revision, members, clock);
    }

    private static bool TryInsert(SqliteConnection connection, SqliteTransaction transaction, Room room)
    {
        using var command = RoomCommand(connection, transaction, room, """
            INSERT INTO rooms (code, host_id, mode, theme, corner, started, revision,
                match_layout, match_cells, ruleset_version, layout_preference, game_options, game_state)
            VALUES ($code, $host, $mode, $theme, $corner, $started, $revision, $layout, $cells, $ruleset, $preference, $options, $game)
            ON CONFLICT(code) DO NOTHING;
            """);
        command.Parameters.AddWithValue("$host", room.HostId);
        return command.ExecuteNonQuery() == 1;
    }

    private static SqliteCommand RoomCommand(SqliteConnection connection, SqliteTransaction transaction, Room room, string sql)
    {
        var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;
        command.Parameters.AddWithValue("$code", room.Code);
        command.Parameters.AddWithValue("$mode", room.Settings.Mode.Id);
        command.Parameters.AddWithValue("$theme", room.Settings.Theme);
        command.Parameters.AddWithValue("$corner", room.Settings.Corner);
        command.Parameters.AddWithValue("$started", room.Started);
        command.Parameters.AddWithValue("$revision", room.Revision);
        command.Parameters.AddWithValue("$layout", (object?)room.Match?.Layout ?? DBNull.Value);
        command.Parameters.AddWithValue("$cells", (object?)room.Match?.CellCount ?? DBNull.Value);
        command.Parameters.AddWithValue("$ruleset", (object?)room.Match?.RulesetVersion ?? DBNull.Value);
        command.Parameters.AddWithValue("$preference", room.Settings.LayoutPreference);
        command.Parameters.AddWithValue("$options", JsonSerializer.Serialize(room.Settings.Economy));
        command.Parameters.AddWithValue("$game", room.Game == null ? DBNull.Value : JsonSerializer.Serialize(room.Game));
        return command;
    }

    private static void SaveMembers(SqliteConnection connection, SqliteTransaction transaction, Room room)
    {
        using var remove = connection.CreateCommand();
        remove.Transaction = transaction;
        remove.CommandText = "DELETE FROM room_members WHERE room_code = $code;";
        remove.Parameters.AddWithValue("$code", room.Code);
        remove.ExecuteNonQuery();

        using var insert = connection.CreateCommand();
        insert.Transaction = transaction;
        insert.CommandText = """
            INSERT INTO room_members (room_code, account_id, seat, ready, active)
            VALUES ($code, $id, $seat, $ready, $active);
            """;
        insert.Parameters.AddWithValue("$code", room.Code);
        var id = insert.Parameters.Add("$id", SqliteType.Integer);
        var seat = insert.Parameters.Add("$seat", SqliteType.Integer);
        var ready = insert.Parameters.Add("$ready", SqliteType.Integer);
        var active = insert.Parameters.Add("$active", SqliteType.Integer);
        foreach (var member in room.Members)
        {
            id.Value = member.AccountId;
            seat.Value = member.Seat.HasValue ? member.Seat.Value : DBNull.Value;
            ready.Value = member.Ready;
            active.Value = member.Active;
            insert.ExecuteNonQuery();
        }
    }
}
