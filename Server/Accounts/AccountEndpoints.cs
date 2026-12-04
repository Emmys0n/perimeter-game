using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.RateLimiting;

namespace Perimeter.Server.Accounts;

internal static class AccountEndpoints
{
    private const string SessionCookie = "perimeter_session";
    private const string CredentialRateLimit = "credentials";
    private const string SessionRateLimit = "sessions";

    public static void AddAccountServices(this WebApplicationBuilder builder)
    {
        builder.Services.AddOptions<AccountOptions>()
            .Bind(builder.Configuration.GetSection("Accounts"))
            .Validate(options => !string.IsNullOrWhiteSpace(options.DatabasePath)
                && options.SessionLifetime > TimeSpan.Zero && options.SessionLifetime <= TimeSpan.FromDays(365)
                && options.PresenceGrace >= TimeSpan.FromSeconds(3) && options.PresenceGrace <= TimeSpan.FromMinutes(5),
                "Accounts configuration contains an invalid database path or duration.")
            .ValidateOnStart();
        builder.Services.Configure<PasswordHasherOptions>(options => options.IterationCount = 220_000);
        builder.Services.AddSingleton<IPasswordHasher<string>, PasswordHasher<string>>();
        builder.Services.AddSingleton(TimeProvider.System);
        builder.Services.AddSingleton<PerimeterDatabase>();
        builder.Services.AddSingleton<IAccountStore, SqliteAccountStore>();
        builder.Services.AddSingleton<AccountService>();
        builder.Services.AddRateLimiter(options =>
        {
            options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, bool>(context =>
                context.GetEndpoint()?.Metadata.GetMetadata<EnableRateLimitingAttribute>()?.PolicyName == CredentialRateLimit
                    ? RateLimitPartition.GetConcurrencyLimiter(true, _ => new ConcurrencyLimiterOptions { PermitLimit = 8 })
                    : RateLimitPartition.GetNoLimiter(false));
            AddIpRateLimit(options, CredentialRateLimit, 30, TimeSpan.FromMinutes(1));
            AddIpRateLimit(options, SessionRateLimit, 120, TimeSpan.FromSeconds(10));
            options.AddConcurrencyLimiter(ProbeSocket.ConnectionLimit, limit => limit.PermitLimit = 24);
            options.OnRejected = async (context, cancellation) =>
            {
                context.HttpContext.Response.StatusCode = StatusCodes.Status429TooManyRequests;
                await context.HttpContext.Response.WriteAsJsonAsync(new { code = "too_many_attempts" }, cancellation);
            };
        });
    }

    private static void AddIpRateLimit(RateLimiterOptions options, string policy, int count, TimeSpan window)
    {
        options.AddPolicy(policy, context => RateLimitPartition.GetFixedWindowLimiter(
            context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions { PermitLimit = count, Window = window }));
    }

    public static void MapAccounts(this WebApplication app)
    {
        _ = app.Services.GetRequiredService<AccountService>();
        app.UseWhen(context => context.Request.Path.StartsWithSegments("/api"), branch => branch.Use(async (context, next) =>
        {
            context.Response.Headers.CacheControl = "no-store";
            if (!HttpMethods.IsGet(context.Request.Method))
            {
                var bodyLimit = context.Features.Get<IHttpMaxRequestBodySizeFeature>();
                if (bodyLimit is { IsReadOnly: false }) bodyLimit.MaxRequestBodySize = 4096;
                if (context.Request.Headers.TryGetValue("Origin", out var origins)
                    && (origins.Count != 1 || !RequestOrigin.Matches(context.Request, origins[0])))
                {
                    await Error("forbidden_origin", StatusCodes.Status403Forbidden).ExecuteAsync(context);
                    return;
                }
            }

            await next(context);
        }));
        app.UseRateLimiter();

        var accounts = app.MapGroup("/api/account");
        accounts.MapPost("/register", (Credentials credentials, HttpContext context, AccountService service) =>
            SignIn(context, service.Register(credentials))).RequireRateLimiting(CredentialRateLimit);
        accounts.MapPost("/login", (Credentials credentials, HttpContext context, AccountService service) =>
            SignIn(context, service.Login(credentials))).RequireRateLimiting(CredentialRateLimit);
        accounts.MapGet("/session", (HttpContext context, AccountService service) =>
            service.FindSession(SessionToken(context)) is { } account ? Results.Ok(new { account.Login }) : Unauthorized())
            .RequireRateLimiting(SessionRateLimit);
        accounts.MapPost("/logout", (HttpContext context, AccountService service) =>
        {
            service.Logout(SessionToken(context));
            context.Response.Cookies.Delete(SessionCookie, CookieSettings(context.Request));
            return Results.Ok(new { ok = true });
        }).RequireRateLimiting(SessionRateLimit);
        app.MapPost("/api/presence/heartbeat", (HttpContext context, AccountService service) =>
            service.Heartbeat(SessionToken(context)) is { } snapshot ? Results.Ok(snapshot) : Unauthorized())
            .RequireRateLimiting(SessionRateLimit);
    }

    private static IResult SignIn(HttpContext context, SignInResult result)
    {
        if (result.Session == null)
        {
            var status = result.Error switch
            {
                "login_taken" => StatusCodes.Status409Conflict,
                "invalid_credentials" => StatusCodes.Status401Unauthorized,
                _ => StatusCodes.Status400BadRequest
            };
            return Error(result.Error!, status);
        }

        var cookie = CookieSettings(context.Request);
        cookie.Expires = result.Session.ExpiresAt;
        context.Response.Cookies.Append(SessionCookie, result.Session.Token, cookie);
        return Results.Ok(new { result.Login });
    }

    private static CookieOptions CookieSettings(HttpRequest request) => new()
    {
        Path = "/",
        HttpOnly = true,
        Secure = request.IsHttps,
        SameSite = SameSiteMode.Strict,
        IsEssential = true
    };

    internal static string? SessionToken(HttpContext context) => context.Request.Cookies[SessionCookie];
    internal static IResult Unauthorized() => Error("unauthenticated", StatusCodes.Status401Unauthorized);
    private static IResult Error(string code, int status) => Results.Json(new { code }, statusCode: status);
}
