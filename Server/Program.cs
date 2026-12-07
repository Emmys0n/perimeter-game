using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Extensions.FileProviders;
using Perimeter.Server.Accounts;
using Perimeter.Server.Cosmetics;
using Perimeter.Server.Matches;
using Perimeter.Server.Rooms;

var builder = WebApplication.CreateBuilder(args);
builder.AddAccountServices();
builder.Services.AddSingleton<ICosmeticCatalog, CosmeticCatalog>();
builder.Services.AddSingleton<ICosmeticStore, SqliteCosmeticStore>();
builder.Services.AddSingleton<CosmeticService>();
builder.Services.AddSingleton<IRoomStore, SqliteRoomStore>();
builder.Services.AddSingleton<IBoardRulesCatalog, BoardRulesCatalog>();
builder.Services.AddSingleton<IDiceSource, RandomDiceSource>();
builder.Services.AddSingleton<IChanceSource, RandomChanceSource>();
var app = builder.Build();
var webRoot = app.Configuration["WebBuild"];
var releaseRoot = app.Configuration["ReleaseRoot"];
var types = new FileExtensionContentTypeProvider();
types.Mappings[".data"] = "application/octet-stream";
types.Mappings[".wasm"] = "application/wasm";

if (app.Configuration.GetValue<bool>("UseLoopbackProxy"))
    app.UseForwardedHeaders(new ForwardedHeadersOptions
    {
        ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto
    });

if (!string.IsNullOrWhiteSpace(releaseRoot))
{
    var version = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "release-id.txt")).Trim();
    if (version.Length != 40 || version.Any(character => !Uri.IsHexDigit(character)))
        throw new InvalidOperationException("Invalid release ID.");

    var webReleases = Path.GetFullPath(Path.Combine(releaseRoot, "web"));
    var index = File.ReadAllText(Path.Combine(webReleases, version, "index.html"));
    app.UseStaticFiles(new StaticFileOptions
    {
        FileProvider = new PhysicalFileProvider(webReleases),
        RequestPath = "/releases",
        ContentTypeProvider = types,
        OnPrepareResponse = file => file.Context.Response.Headers.CacheControl =
            file.File.Name.EndsWith(".html", StringComparison.OrdinalIgnoreCase)
                ? "no-store"
                : "public, max-age=31536000, immutable"
    });
    IResult ServeIndex(HttpContext context)
    {
        context.Response.Headers.CacheControl = "no-store";
        return Results.Content(index, "text/html; charset=utf-8");
    }

    string[] pageMethods = [HttpMethods.Get, HttpMethods.Head];
    app.MapMethods("/", pageMethods, ServeIndex);
    app.MapMethods("/index.html", pageMethods, ServeIndex);
    app.MapGet("/version", (HttpContext context) =>
    {
        context.Response.Headers.CacheControl = "no-store";
        return Results.Text(version);
    });
}
else if (!string.IsNullOrWhiteSpace(webRoot))
{
    var files = new PhysicalFileProvider(Path.GetFullPath(webRoot));
    app.UseDefaultFiles(new DefaultFilesOptions { FileProvider = files });
    app.UseStaticFiles(new StaticFileOptions
    {
        FileProvider = files,
        ContentTypeProvider = types,
        OnPrepareResponse = file => file.Context.Response.Headers.CacheControl = "no-store"
    });
}

app.UseWebSockets();
app.MapAccounts();
app.MapCosmetics();
app.MapRooms();
app.MapGet("/health", () => Results.Ok(new { status = "ok" }));
app.MapGet("/ws", ProbeSocket.RunAsync).RequireRateLimiting(ProbeSocket.ConnectionLimit);
app.Run();
