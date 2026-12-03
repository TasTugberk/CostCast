using CostCast.Infrastructure;
using CostCast.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddCostCastInfrastructure(builder.Configuration);

var app = builder.Build();

// Development: bring the database schema up to date on start. Production runs migrations as a deploy step.
if (app.Configuration.GetValue<bool>("Database:MigrateOnStartup"))
{
    using var scope = app.Services.CreateScope();
    scope.ServiceProvider.GetRequiredService<CostCastDbContext>().Database.Migrate();
}

// API
var api = app.MapGroup("/api");
api.MapGet("/health", async (CostCastDbContext db) =>
{
    var dbOk = await db.Database.CanConnectAsync();
    return Results.Ok(new { status = dbOk ? "ok" : "database unavailable", database = dbOk, time = DateTimeOffset.Now });
});

// React app (built into wwwroot by the Web project); unknown routes fall back to index.html.
app.UseDefaultFiles();
app.UseStaticFiles();
app.MapFallbackToFile("index.html");

app.Run();

public partial class Program;
