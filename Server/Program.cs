using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Extensions.FileProviders;

var builder = WebApplication.CreateBuilder(args);
var app = builder.Build();
var webRoot = app.Configuration["WebBuild"];

if (!string.IsNullOrWhiteSpace(webRoot))
{
    var files = new PhysicalFileProvider(Path.GetFullPath(webRoot));
    var types = new FileExtensionContentTypeProvider();
    types.Mappings[".data"] = "application/octet-stream";
    types.Mappings[".wasm"] = "application/wasm";
    app.UseDefaultFiles(new DefaultFilesOptions { FileProvider = files });
    app.UseStaticFiles(new StaticFileOptions { FileProvider = files, ContentTypeProvider = types });
}

app.UseWebSockets();
app.MapGet("/health", () => Results.Ok(new { status = "ok" }));
app.MapGet("/ws", ProbeSocket.RunAsync);
app.Run();
