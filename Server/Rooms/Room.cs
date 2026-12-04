using Perimeter.Server.Accounts;

namespace Perimeter.Server.Rooms;

internal sealed class Room
{
    private readonly List<RoomMember> members;

    public Room(string code, long hostId, string mode, string theme, string corner,
        bool started, int revision, IEnumerable<RoomMember> members)
    {
        Code = code;
        HostId = hostId;
        Mode = RoomCatalog.FindMode(mode) ?? throw new InvalidOperationException($"Unknown saved room mode '{mode}'.");
        Theme = theme;
        Corner = corner;
        Started = started;
        Revision = revision;
        this.members = members.ToList();
    }

    public static Room Create(string code, CurrentAccount host) => new(code, host.Id, "free", "city", "park", false, 0,
        [new RoomMember(host.Id, host.Login, 0, false, true)]);

    public string Code { get; }
    public long HostId { get; }
    public RoomMode Mode { get; private set; }
    public string Theme { get; private set; }
    public string Corner { get; private set; }
    public bool Started { get; private set; }
    public int Revision { get; private set; }
    public IReadOnlyList<RoomMember> Members => members;

    public string? Join(CurrentAccount account)
    {
        var previous = Member(account.Id);
        if (previous != null)
        {
            if (!previous.Active) Replace(previous with { Active = true });
            return null;
        }

        if (Started) return "room_started";
        if (members.Count >= Mode.Capacity) return "room_full";

        int? seat = Mode.Teams ? null : AvailableSeat();
        members.Add(new RoomMember(account.Id, account.Login, seat, false, true));
        Revision++;
        return null;
    }

    public string? SetOptions(long accountId, string? mode, string? theme, string? corner)
    {
        if (accountId != HostId) return "host_only";
        if (Started) return "room_started";
        var nextMode = mode == null ? Mode : RoomCatalog.FindMode(mode);
        var nextTheme = theme ?? Theme;
        var nextCorner = corner ?? Corner;
        if (nextMode == null || !RoomCatalog.HasTheme(nextTheme) || !RoomCatalog.HasCorner(nextCorner))
            return "invalid_room_options";
        if (members.Count > nextMode.Capacity) return "room_capacity";
        if (Mode == nextMode && Theme == nextTheme && Corner == nextCorner) return null;

        var modeChanged = Mode != nextMode;
        Mode = nextMode;
        Theme = nextTheme;
        Corner = nextCorner;
        for (var index = 0; index < members.Count; index++)
        {
            var member = members[index];
            members[index] = member with { Ready = false, Seat = modeChanged ? (Mode.Teams ? null : index) : member.Seat };
        }

        Revision++;
        return null;
    }

    public string? SelectSeat(long accountId, int seat)
    {
        if (Started) return "room_started";
        if (seat < 0 || seat >= Mode.Capacity) return "invalid_seat";
        var member = Member(accountId);
        if (member is not { Active: true }) return "not_in_room";
        if (member.Seat == seat) return null;
        if (members.Exists(other => other.Seat == seat)) return "seat_taken";

        Replace(member with { Seat = seat, Ready = false });
        return null;
    }

    public string? SetReady(long accountId, bool ready)
    {
        if (Started) return "room_started";
        var member = Member(accountId);
        if (member is not { Active: true }) return "not_in_room";
        if (ready && member.Seat == null) return "seat_required";
        if (member.Ready != ready) Replace(member with { Ready = ready });
        return null;
    }

    public string? Start(long accountId)
    {
        if (accountId != HostId) return "host_only";
        if (Started) return "room_started";
        var reason = StartBlocker();
        if (reason != null) return reason;
        Started = true;
        Revision++;
        return null;
    }

    public string? Leave(long accountId)
    {
        var member = Member(accountId);
        if (member is not { Active: true }) return null;
        if (Started || accountId == HostId)
        {
            Replace(member with { Active = false, Ready = Started && member.Ready });
        }
        else
        {
            members.Remove(member);
            Revision++;
        }

        return null;
    }

    public RoomSnapshot Snapshot(long accountId)
    {
        var viewer = Member(accountId)!;
        var activeCount = members.Count(member => member.Active);
        var playerCount = Started ? members.Count : activeCount;
        var large = (Mode.Teams ? Mode.Capacity : playerCount) >= 6;
        return new RoomSnapshot(Code, Mode.Id, Theme, Corner, Started, Revision,
            large ? "large" : "compact", large ? 48 : 32, activeCount, accountId == HostId,
            viewer.Seat ?? -1, viewer.Ready, Started ? null : StartBlocker(),
            members.Select(member => new RoomPlayer(member.Login, member.Seat ?? -1, member.Ready,
                member.Active, member.AccountId == HostId)).ToArray(),
            RoomCatalog.AvailableModes, RoomCatalog.AvailableThemes, RoomCatalog.AvailableCorners);
    }

    private string? StartBlocker()
    {
        var activeCount = members.Count(member => member.Active);
        if (activeCount < Mode.MinimumPlayers || activeCount > Mode.Capacity)
            return Mode.Teams ? "incomplete_teams" : "player_count";
        if (members.Any(member => !member.Active || member.Seat == null))
            return Mode.Teams ? "incomplete_teams" : "seat_required";
        return members.Any(member => !member.Ready) ? "players_not_ready" : null;
    }

    private RoomMember? Member(long accountId) => members.Find(member => member.AccountId == accountId);

    private int AvailableSeat() => Enumerable.Range(0, Mode.Capacity).First(seat => !members.Exists(member => member.Seat == seat));

    private void Replace(RoomMember member)
    {
        members[members.FindIndex(current => current.AccountId == member.AccountId)] = member;
        Revision++;
    }
}

internal sealed record RoomMember(long AccountId, string Login, int? Seat, bool Ready, bool Active);
internal sealed record RoomPlayer(string Login, int Seat, bool Ready, bool Active, bool Host);
internal sealed record RoomSnapshot(string Code, string Mode, string Theme, string Corner, bool Started, int Revision,
    string Layout, int CellCount, int ActiveCount, bool ViewerIsHost, int ViewerSeat, bool ViewerReady, string? StartBlocker,
    RoomPlayer[] Players, IReadOnlyList<RoomMode> Modes, IReadOnlyList<RoomChoice> Themes, IReadOnlyList<RoomChoice> Corners);
