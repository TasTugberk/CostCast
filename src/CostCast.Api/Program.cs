using CostCast.Api.Admin;
using CostCast.Api.Auth;
using CostCast.Api.Catalog;
using CostCast.Api.Projects;
using CostCast.Api.Revs;
using System.Text.Json.Serialization;
using CostCast.Infrastructure;
using CostCast.Infrastructure.Data;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddCostCastInfrastructure(builder.Configuration);
builder.Services.AddCostCastAuth();
builder.Services.AddHostedService<NotePublisherService>();
builder.Services.AddProblemDetails();
// Sign-in cookies are encrypted with Data Protection keys. On the server they are kept in a folder outside the
// app (set by the deploy script), so app pool recycles and deploys don't sign everyone out.
var keysPath = builder.Configuration["DataProtection:KeysPath"];
if (!string.IsNullOrWhiteSpace(keysPath))
{
    var dp = builder.Services.AddDataProtection().SetApplicationName("CostCast").PersistKeysToFileSystem(new DirectoryInfo(keysPath));
    if (OperatingSystem.IsWindows()) dp.ProtectKeysWithDpapi();
}
// Enums travel as names ("Contract", "Won"), not numbers.
builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));

var app = builder.Build();

// Development: bring the database schema up to date on start. Production runs migrations as a deploy step.
if (app.Configuration.GetValue<bool>("Database:MigrateOnStartup"))
{
    using var scope = app.Services.CreateScope();
    scope.ServiceProvider.GetRequiredService<CostCastDbContext>().Database.Migrate();
}

// Malformed requests answer 400, not 500.
app.UseExceptionHandler(new ExceptionHandlerOptions
{
    StatusCodeSelector = ex => ex is BadHttpRequestException bad ? bad.StatusCode : StatusCodes.Status500InternalServerError
});
// Static files (the React app, fonts) are public; the API needs a signed-in user.
app.UseDefaultFiles();
app.UseStaticFiles();
app.UseAuthentication();
app.UseAuthorization();

app.MapGet("/api/health", async (CostCastDbContext db) =>
{
    var dbOk = await db.Database.CanConnectAsync();
    return Results.Ok(new { status = dbOk ? "ok" : "database unavailable", database = dbOk, time = DateTimeOffset.Now });
}).AllowAnonymous();
app.MapAuthEndpoints();
app.MapUserEndpoints();
app.MapCatalogEndpoints();
app.MapProjectEndpoints();
app.MapRevEndpoints();

// Unknown API addresses answer 404 instead of falling through to the React page.
app.Map("/api/{**rest}", () => Results.NotFound()).AllowAnonymous();
// React routes fall back to index.html (public; the app shows the login page when /api/auth/me says 401).
app.MapFallbackToFile("index.html").AllowAnonymous();

app.Run();

public partial class Program;
