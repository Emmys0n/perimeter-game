using Perimeter.Server.Accounts;
using Perimeter.Server.Cosmetics;
using Perimeter.Server.Matches;

namespace Perimeter.Server.Rooms;

internal sealed class Room
{
    public const int CodeLength = 8;
    private readonly List<RoomMember> members;
    private readonly TimeProvider clock;

    public Room(string code, long hostId, string mode, string theme, string corner,
        string layoutPreference, MatchOptions economy, MatchConfiguration? match, MatchState? game,
        int revision, IEnumerable<RoomMember> members, TimeProvider? clock = null)
    {
        Code = code;
        this.clock = clock ?? TimeProvider.System;
        HostId = hostId;
        var savedMode = RoomCatalog.FindMode(mode) ?? throw new InvalidOperationException($"Unknown saved room mode '{mode}'.");
        var graceExtension = Math.Max(0, MatchOptions.MinimumDebtGraceRounds - economy.DebtGraceRounds);
        Settings = new RoomSettings(savedMode, theme, corner, layoutPreference,
            economy with { DebtGraceRounds = economy.DebtGraceRounds + graceExtension });
        Match = match;
        Revision = revision;
        this.members = members.ToList();
        Game = match != null ? game ?? CreateGame(match) : null;
        if (graceExtension > 0 && Game?.Debts is { Length: > 0 } debts)
            Game = Game with { Debts = debts.Select(debt => debt with { DueRound = debt.DueRound + graceExtension }).ToArray() };
    }

    public static Room Create(string code, CurrentAccount host) =>
        new(code, host.Id, "free", RoomCatalog.DefaultTheme, "park", "auto", MatchOptions.MarketDefault, null, null, 0,
            [new RoomMember(host.Id, host.Login, 0, false, true)]);

    public string Code { get; }
    public long HostId { get; }
    public RoomSettings Settings { get; private set; }
    private RoomMode Mode => Settings.Mode;
    public MatchConfiguration? Match { get; private set; }
    public MatchState? Game { get; private set; }
    public bool Started => Match != null;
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

    public string? SetOptions(long accountId, RoomSettingsChange change)
    {
        if (accountId != HostId) return "host_only";
        if (Started) return "room_started";
        var nextMode = change.Mode == null ? Mode : RoomCatalog.FindMode(change.Mode);
        if (nextMode == null || (change.Theme != null && !RoomCatalog.HasTheme(change.Theme))
            || (change.Corner != null && !RoomCatalog.HasCorner(change.Corner))
            || (change.LayoutPreference != null && !RoomCatalog.HasLayout(change.LayoutPreference)))
            return "invalid_room_options";
        if (members.Count > nextMode.Capacity) return "room_capacity";

        UpdateSettings(Settings with
        {
            Mode = nextMode, Theme = change.Theme ?? Settings.Theme, Corner = change.Corner ?? Settings.Corner,
            LayoutPreference = change.LayoutPreference ?? Settings.LayoutPreference
        });
        return null;
    }

    public string? SetEconomy(long accountId, MatchOptions economy)
    {
        if (accountId != HostId) return "host_only";
        if (Started) return "room_started";
        if (!economy.IsValid()) return "invalid_economy";
        UpdateSettings(Settings with { Economy = economy });
        return null;
    }

    private void UpdateSettings(RoomSettings next)
    {
        if (next == Settings) return;
        var modeChanged = Mode != next.Mode;
        Settings = next;
        for (var index = 0; index < members.Count; index++)
        {
            var member = members[index];
            members[index] = member with { Ready = false, Seat = modeChanged ? (Mode.Teams ? null : index) : member.Seat };
        }

        Revision++;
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
        Match = MatchConfiguration.Perimeter;
        Game = CreateGame(Match) with { StartedAt = clock.GetUtcNow().ToUnixTimeSeconds() };
        Revision++;
        return null;
    }

    public string? SendMessage(long accountId, string? message)
    {
        if (Game is not { } state) return "match_not_started";
        if (Member(accountId) is not { Active: true, Seat: { } seat }) return "not_in_room";
        var text = message?.Trim();
        if (string.IsNullOrEmpty(text) || text.Length > 240 || text.Any(char.IsControl)) return "invalid_room_message";

        var sender = state.Players.Single(player => player.Seat == seat);
        Game = state.Append(new MatchEvent("chat", seat, sender.Position, 0, text));
        Revision++;
        return null;
    }

    public string? Play(long accountId, int expectedRevision, MatchAction action, IBoardRulesCatalog boards,
        Func<DiceRoll> roll, int? position = null, Func<int, int>? choose = null) =>
        ApplyGameAction(accountId, expectedRevision, boards, choose, (match, seat) => match.Act(seat, action, roll, position));

    public string? ProposeTrade(long accountId, int expectedRevision, IBoardRulesCatalog boards,
        int target, TradeSide offer, TradeSide request) =>
        ApplyGameAction(accountId, expectedRevision, boards, null, (match, seat) => match.ProposeTrade(seat, target, offer, request));

    public string? ResolveTrade(long accountId, int expectedRevision, IBoardRulesCatalog boards,
        Func<int, int> choose, int id, bool accept) =>
        ApplyGameAction(accountId, expectedRevision, boards, choose, (match, seat) => match.ResolveTrade(seat, id, accept));

    private string? ApplyGameAction(long accountId, int expectedRevision, IBoardRulesCatalog boards,
        Func<int, int>? choose, Func<ClassicMatch, int, string?> apply)
    {
        if (Game is not { } state || Match is not { } configuration) return "match_not_started";
        if (Revision != expectedRevision) return "match_changed";
        if (Member(accountId) is not { Active: true, Seat: { } seat }) return "not_in_room";

        var match = new ClassicMatch(boards.Get(configuration), Settings.Economy, state, Settings.Corner, choose,
            boards.GetEvents(configuration), configuration.MarketRules);
        var error = apply(match, seat);
        if (error != null) return error;
        Game = match.State.Phase == MatchPhase.Finished && state.Phase != MatchPhase.Finished
            ? match.State with { FinishedAt = clock.GetUtcNow().ToUnixTimeSeconds() }
            : match.State;
        Revision++;
        return null;
    }

    private MatchState CreateGame(MatchConfiguration configuration) => ClassicMatch.Create(members.Select(member =>
    {
        var seat = member.Seat ?? throw new InvalidOperationException("A started match has an unseated player.");
        return new MatchSeat(seat, Mode.Teams ? seat / Mode.TeamSize : seat, member.Skins);
    }), Settings.Economy, configuration.MarketRules);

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

    public RoomSnapshot Snapshot(long accountId, IBoardRulesCatalog? boards = null)
    {
        var viewer = Member(accountId)!;
        var activeCount = members.Count(member => member.Active);
        var configuration = Match ?? MatchConfiguration.Perimeter;
        var board = Game == null ? null : boards?.Get(configuration);
        return new RoomSnapshot(Code, Mode.Id, Settings.Theme, Settings.Corner, Started, Revision,
            configuration.Layout, configuration.CellCount, configuration.RulesetVersion, Settings.LayoutPreference, activeCount, accountId == HostId,
            viewer.Seat ?? -1, viewer.Ready, Started ? null : StartBlocker(),
            members.Select(member => new RoomPlayer(member.Login, member.Seat ?? -1, member.Ready,
                member.Active, member.AccountId == HostId)).ToArray(),
            RoomCatalog.AvailableModes, RoomCatalog.AvailableThemes, RoomCatalog.AvailableCorners, RoomCatalog.AvailableLayouts,
            Settings.Economy, Game == null ? null : new RoomGameSnapshot(Game.Round,
                Game.Phase == MatchPhase.Finished ? -1 : Game.Players[Game.TurnIndex].Seat, Game.Phase.ToString().ToLowerInvariant(),
                Game.LastRoll, Game.LastEvent, Game.Properties.Select(property =>
                {
                    var rent = board == null ? (RentQuote?)null : RentQuote.For(board, property, Game.Properties);
                    var buildBlocker = board != null && property.Seat == Game.Players[Game.TurnIndex].Seat
                        ? BranchRules.BuildBlocker(board, Game, property, configuration.MarketRules) : null;
                    return new RoomProperty(property.Position, property.Seat, property.Mortgaged, property.Level,
                        rent.HasValue, rent?.Amount ?? 0, rent?.MultiplyByDice ?? false, buildBlocker,
                        board == null ? 0 : BranchRules.SalePrice(board[property.Position], property),
                        board != null && configuration.MarketRules && BranchRules.HasBranchesInGroup(board, Game.Properties, property));
                }).ToArray(), Game.Players.Select(player =>
                {
                    var debts = (Game.Debts ?? []).Where(debt => debt.Seat == player.Seat).ToArray();
                    return new RoomMatchPlayer(player.Seat, player.Team, player.Position, player.Balance, player.Eliminated,
                        player.Jailed, player.JailAttempts, player.ReleaseRoll != null,
                        debts.Any(debt => debt.IsJailFee), debts.Sum(debt => debt.Amount),
                        debts.Length == 0 ? 0 : debts.Min(debt => debt.DueRound), player.Skins ?? CosmeticSelection.Default,
                        player.TurnsToSkip);
                }).ToArray(), Game.Winners, Game.RecentEvents ?? [], Game.Doubles > 0 && Game.Phase == MatchPhase.Roll,
                Game.Jackpot, (Game.Trades ?? []).Where(trade => viewer.Seat is { } seat && trade.Involves(seat)).ToArray(),
                Game.LastRollSeat, Game.StartedAt, Game.FinishedAt, Game.RollNumber, Game.AfterJailMove, Game.Auction,
                Game.PaymentDue?.Amount ?? 0, Game.PaymentDue?.Title, Game.PendingEvent, Game.ActionSeat,
                Game.PaymentDue?.ActiveCharges.FirstOrDefault()?.CreditorSeat ?? -1),
            configuration.MarketRules ? MatchOptions.ExactStartBonus : 0);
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

internal sealed record RoomMember(long AccountId, string Login, int? Seat, bool Ready, bool Active, CosmeticSelection? Skins = null);
internal sealed record RoomPlayer(string Login, int Seat, bool Ready, bool Active, bool Host);
internal sealed record RoomSnapshot(string Code, string Mode, string Theme, string Corner, bool Started, int Revision,
    string Layout, int CellCount, string RulesetVersion, string LayoutPreference, int ActiveCount,
    bool ViewerIsHost, int ViewerSeat, bool ViewerReady, string? StartBlocker, RoomPlayer[] Players, IReadOnlyList<RoomMode> Modes,
    IReadOnlyList<RoomChoice> Themes, IReadOnlyList<RoomChoice> Corners, IReadOnlyList<RoomChoice> Layouts,
    MatchOptions Economy, RoomGameSnapshot? Game, int ExactStartBonus);
internal sealed record RoomGameSnapshot(int Round, int TurnSeat, string Phase, DiceRoll? LastRoll, MatchEvent? LastEvent,
    RoomProperty[] Properties, RoomMatchPlayer[] Players, int[] Winners, MatchEvent[] RecentEvents, bool BonusRoll,
    int Jackpot, MatchTrade[] Trades, int LastRollSeat, long StartedAt, long FinishedAt, int RollNumber, bool AfterJailMove,
    MatchAuction? Auction, int PaymentAmount, string? PaymentTitle, MatchPendingEvent? PendingEvent,
    int ActionSeat, int PaymentRecipientSeat);
internal sealed record RoomProperty(int Position, int Seat, bool Mortgaged, int Level, bool HasRent, int Rent, bool DiceRent,
    string? BranchBuildBlocker, int BranchSalePrice, bool TradeBlocked);
internal sealed record RoomMatchPlayer(int Seat, int Team, int Position, int Balance, bool Eliminated, bool Jailed,
    int JailAttempts, bool HasReleaseRoll, bool WaitingForJailPayment, int Debt, int DebtDueRound, CosmeticSelection Skins,
    int TurnsToSkip);
