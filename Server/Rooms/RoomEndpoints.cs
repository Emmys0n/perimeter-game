using Perimeter.Server.Accounts;
using Perimeter.Server.Matches;

namespace Perimeter.Server.Rooms;

internal static class RoomEndpoints
{
    public static void MapRooms(this WebApplication app)
    {
        _ = RoomCatalog.AvailableThemes;
        _ = app.Services.GetRequiredService<IBoardRulesCatalog>();
        var rooms = app.MapGroup("/api/rooms").RequireRateLimiting(AccountEndpoints.SessionRateLimit);
        rooms.MapGet("/current", (HttpContext context, AccountService accounts, IRoomStore store) =>
            ForAccount(context, accounts, store.Current));
        rooms.MapPost("/create", (HttpContext context, AccountService accounts, IRoomStore store) =>
            ForAccount(context, accounts, store.Create));
        rooms.MapPost("/join", (CodeRequest request, HttpContext context, AccountService accounts, IRoomStore store) =>
            ForAccount(context, accounts, account =>
            {
                var code = request.Code?.Trim().ToUpperInvariant();
                return code?.Length == Room.CodeLength && code.All(char.IsAsciiLetterOrDigit)
                    ? store.Join(account, code) : new RoomResult(Error: "room_not_found");
            }));
        rooms.MapPost("/settings", (SettingsRequest request, HttpContext context, AccountService accounts, IRoomStore store) =>
            ForAccount(context, accounts, account => store.Apply(account, request.Code,
                room => room.SetOptions(account.Id, new RoomSettingsChange(Optional(request.Mode), Optional(request.Theme),
                    Optional(request.Corner), Optional(request.LayoutPreference))))));
        rooms.MapPost("/seat", (SeatRequest request, HttpContext context, AccountService accounts, IRoomStore store) =>
            ForAccount(context, accounts, account => store.Apply(account, request.Code,
                room => request.Seat.HasValue ? room.SelectSeat(account.Id, request.Seat.Value) : "invalid_seat")));
        rooms.MapPost("/economy", (EconomyRequest request, HttpContext context, AccountService accounts, IRoomStore store) =>
            ForAccount(context, accounts, account => store.Apply(account, request.Code,
                room => request is { StartingCash: int cash, LapBonus: int bonus, RoundLimit: int limit }
                    ? room.SetEconomy(account.Id, new MatchOptions(cash, bonus, limit,
                        request.JailFee ?? room.Settings.Economy.JailFee,
                        request.DebtGraceRounds ?? room.Settings.Economy.DebtGraceRounds,
                        request.BoardFee ?? room.Settings.Economy.BoardFee,
                        request.RouletteStake ?? room.Settings.Economy.RouletteStake)) : "invalid_economy")));
        rooms.MapPost("/move", (MoveRequest request, HttpContext context, AccountService accounts,
                IRoomStore store, IBoardRulesCatalog boards, IDiceSource dice, IChanceSource chance) =>
            ForAccount(context, accounts, account =>
            {
                var action = request.GameAction switch
                {
                    "roll" => MatchAction.Roll, "buy" => MatchAction.Buy, "end" => MatchAction.End,
                    "start-turn" => MatchAction.Start, "pay-debt" => MatchAction.PayDebt,
                    "forfeit" => MatchAction.Forfeit, "mortgage" => MatchAction.Mortgage,
                    "redeem" => MatchAction.Redeem, "roulette-play" => MatchAction.RoulettePlay,
                    "roulette-pass" => MatchAction.RoulettePass, "improve" => MatchAction.Improve,
                    "sell-branch" => MatchAction.SellBranch,
                    "jail-buyout" => MatchAction.JailBuyout, "jail-pay" => MatchAction.JailPay,
                    "pay" or "rent-pay" => MatchAction.Pay, "confirm-event" => MatchAction.ConfirmEvent,
                    "auction-bid" => MatchAction.AuctionBid, "auction-pass" => MatchAction.AuctionPass, _ => (MatchAction?)null
                };
                return action.HasValue && request.ExpectedRevision is int revision
                    ? store.Apply(account, request.Code, room => room.Play(account.Id, revision, action.Value, boards,
                        dice.Roll, request.Position, chance.Next))
                    : new RoomResult(Error: "invalid_match_action");
            }));
        rooms.MapPost("/trade", (TradeRequest request, HttpContext context, AccountService accounts, IRoomStore store,
                IBoardRulesCatalog boards, IChanceSource chance) =>
            ForAccount(context, accounts, account => store.Apply(account, request.Code, room => request switch
            {
                { TradeAction: "propose", ExpectedRevision: int revision, TargetSeat: int target,
                    Offer: { Cash: int offered } offer, Request: { Cash: int requested } other } =>
                    room.ProposeTrade(account.Id, revision, boards, target, new TradeSide(offered, offer.Properties ?? []),
                        new TradeSide(requested, other.Properties ?? [])),
                { TradeAction: "accept" or "cancel", ExpectedRevision: int revision, TradeId: int id } =>
                    room.ResolveTrade(account.Id, revision, boards, chance.Next, id, request.TradeAction == "accept"),
                _ => "invalid_trade"
            })));
        rooms.MapPost("/chat", (ChatRequest request, HttpContext context, AccountService accounts, IRoomStore store) =>
            ForAccount(context, accounts, account => store.Apply(account, request.Code,
                room => room.SendMessage(account.Id, request.Message))));
        rooms.MapPost("/ready", (ReadyRequest request, HttpContext context, AccountService accounts, IRoomStore store) =>
            ForAccount(context, accounts, account => store.Apply(account, request.Code,
                room => request.Ready.HasValue ? room.SetReady(account.Id, request.Ready.Value) : "invalid_ready")));
        rooms.MapPost("/start", (CodeRequest request, HttpContext context, AccountService accounts, IRoomStore store) =>
            ForAccount(context, accounts, account => store.Apply(account, request.Code, room => room.Start(account.Id))));
        rooms.MapPost("/leave", (CodeRequest request, HttpContext context, AccountService accounts, IRoomStore store) =>
            ForAccount(context, accounts, account => store.Apply(account, request.Code, room => room.Leave(account.Id), leaving: true)));
    }

    private static IResult ForAccount(HttpContext context, AccountService accounts, Func<CurrentAccount, RoomResult> action)
    {
        if (accounts.FindSession(AccountEndpoints.SessionToken(context)) is not { } account)
            return AccountEndpoints.Unauthorized();

        var result = action(account);
        if (result.Error == null) return Results.Ok(new { result.Room });
        var status = result.Error switch
        {
            "room_not_found" or "not_in_room" or "trade_not_found" => StatusCodes.Status404NotFound,
            "host_only" or "trade_recipient_only" => StatusCodes.Status403Forbidden,
            "invalid_room_options" or "invalid_seat" or "invalid_ready" or "invalid_economy" or "invalid_trade" or "invalid_room_message" =>
                StatusCodes.Status400BadRequest,
            _ => StatusCodes.Status409Conflict
        };
        return Results.Json(new { code = result.Error }, statusCode: status);
    }

    private static string? Optional(string? value) => string.IsNullOrEmpty(value) ? null : value;

    private sealed record CodeRequest(string? Code);
    private sealed record SettingsRequest(string? Code, string? Mode, string? Theme, string? Corner, string? LayoutPreference);
    private sealed record SeatRequest(string? Code, int? Seat);
    private sealed record EconomyRequest(string? Code, int? StartingCash, int? LapBonus, int? RoundLimit,
        int? JailFee, int? DebtGraceRounds, int? BoardFee, int? RouletteStake);
    private sealed record MoveRequest(string? Code, string? GameAction, int? ExpectedRevision, int? Position);
    private sealed record TradeRequest(string? Code, string? TradeAction, int? ExpectedRevision, int? TargetSeat, int? TradeId,
        TradeSideRequest? Offer, TradeSideRequest? Request);
    private sealed record TradeSideRequest(int? Cash, int[]? Properties);
    private sealed record ReadyRequest(string? Code, bool? Ready);
    private sealed record ChatRequest(string? Code, string? Message);
}
