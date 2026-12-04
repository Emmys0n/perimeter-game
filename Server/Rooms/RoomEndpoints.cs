using Perimeter.Server.Accounts;

namespace Perimeter.Server.Rooms;

internal static class RoomEndpoints
{
    public static void MapRooms(this WebApplication app)
    {
        _ = RoomCatalog.AvailableThemes;
        var rooms = app.MapGroup("/api/rooms");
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
            "room_not_found" or "not_in_room" => StatusCodes.Status404NotFound,
            "host_only" => StatusCodes.Status403Forbidden,
            "invalid_room_options" or "invalid_seat" or "invalid_ready" => StatusCodes.Status400BadRequest,
            _ => StatusCodes.Status409Conflict
        };
        return Results.Json(new { code = result.Error }, statusCode: status);
    }

    private static string? Optional(string? value) => string.IsNullOrEmpty(value) ? null : value;

    private sealed record CodeRequest(string? Code);
    private sealed record SettingsRequest(string? Code, string? Mode, string? Theme, string? Corner, string? LayoutPreference);
    private sealed record SeatRequest(string? Code, int? Seat);
    private sealed record ReadyRequest(string? Code, bool? Ready);
}
