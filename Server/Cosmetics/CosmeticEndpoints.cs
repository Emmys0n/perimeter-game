using Perimeter.Server.Accounts;

namespace Perimeter.Server.Cosmetics;

internal static class CosmeticEndpoints
{
    public static void MapCosmetics(this WebApplication app)
    {
        _ = app.Services.GetRequiredService<ICosmeticCatalog>();
        var profile = app.MapGroup("/api/cosmetics").RequireRateLimiting(AccountEndpoints.SessionRateLimit);

        profile.MapGet("", (HttpContext context, AccountService accounts, CosmeticService cosmetics) =>
            ForAccount(context, accounts, account => Results.Ok(cosmetics.Read(account))));
        profile.MapPost("", (SelectionRequest request, HttpContext context, AccountService accounts,
                CosmeticService cosmetics) =>
            ForAccount(context, accounts, account =>
            {
                if (request is not { Dice: { } dice, Cells: { } cells })
                    return Results.BadRequest(new { Code = "invalid_cosmetics" });

                return cosmetics.Equip(account.Id, new(dice, cells)) switch
                {
                    null => Results.Ok(cosmetics.Read(account)),
                    "cosmetic_locked" => Results.Conflict(new { Code = "cosmetic_locked" }),
                    var error => Results.BadRequest(new { Code = error })
                };
            }));
        profile.MapPost("/starter-box/open", (OpenBoxRequest request, HttpContext context, AccountService accounts,
                CosmeticService cosmetics) =>
            ForAccount(context, accounts, account =>
            {
                if (request.ExpectedBoxes is not int expected || expected < 0)
                    return Results.BadRequest(new { Code = "invalid_box_count" });

                var (result, error) = cosmetics.OpenStarterBox(account, expected);
                return result != null ? Results.Ok(result) : Results.Conflict(new { Code = error });
            }));
    }

    private static IResult ForAccount(HttpContext context, AccountService accounts, Func<CurrentAccount, IResult> run) =>
        accounts.FindSession(AccountEndpoints.SessionToken(context)) is { } account
            ? run(account)
            : AccountEndpoints.Unauthorized();

    private sealed record SelectionRequest(string? Dice, string? Cells);
    private sealed record OpenBoxRequest(int? ExpectedBoxes);
}
