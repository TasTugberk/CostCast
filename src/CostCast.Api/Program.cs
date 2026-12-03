var builder = WebApplication.CreateBuilder(args);

var app = builder.Build();

// API
var api = app.MapGroup("/api");
api.MapGet("/health", () => Results.Ok(new { status = "ok", time = DateTimeOffset.Now }));

// React app (built into wwwroot by the Web project); unknown routes fall back to index.html.
app.UseDefaultFiles();
app.UseStaticFiles();
app.MapFallbackToFile("index.html");

app.Run();

public partial class Program;
