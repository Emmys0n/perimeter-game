using Perimeter.Server.Accounts;

namespace Perimeter.Server.Cosmetics;

internal static class CosmeticEndpoints
{
    public static void MapCosmetics(this WebApplication app)
    {
        _ = app.Services.GetRequiredService<ICosmeticCatalog>();
        var profile = app.MapGroup("/api/cosmetics").RequireRateLimiting(AccountEndpoints.SessionRateLimit);

        profile.MapGet("", (HttpContext context, AccountService accounts, ICosmeticStore store) =>
            ForAccount(context, accounts, account => Results.Ok(new { account.Login, Selection = store.Get(account.Id) })));
        profile.MapPost("", (SelectionRequest request, HttpContext context, AccountService accounts,
                ICosmeticStore store, ICosmeticCatalog catalog) =>
            ForAccount(context, accounts, account =>
            {
                if (request is not { Dice: { } dice, Cells: { } cells })
                    return Results.BadRequest(new { Code = "invalid_cosmetics" });

                var selection = new CosmeticSelection(dice, cells);
                if (!catalog.Contains(selection))
                    return Results.BadRequest(new { Code = "invalid_cosmetics" });

                store.Save(account.Id, selection);
                return Results.Ok(new { account.Login, Selection = selection });
            }));
    }

    private static IResult ForAccount(HttpContext context, AccountService accounts, Func<CurrentAccount, IResult> run) =>
        accounts.FindSession(AccountEndpoints.SessionToken(context)) is { } account
            ? run(account)
            : AccountEndpoints.Unauthorized();

    private sealed record SelectionRequest(string? Dice, string? Cells);
}
