using CostCast.Api.Admin;
using CostCast.Api.Auth;
using CostCast.Api.Catalog;
using CostCast.Api.Projects;
using CostCast.Api.Revs;
using CostCast.Api.Reports;
using System.Text.Json.Serialization;
using CostCast.Infrastructure;
using CostCast.Infrastructure.Data;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Serilog;
using Serilog.Context;
using Serilog.Events;

// Until the configuration is read, problems go to the console (and to the IIS stdout log if it is switched on).
Log.Logger = new LoggerConfiguration().WriteTo.Console().CreateBootstrapLogger();

try
{
    var builder = WebApplication.CreateBuilder(args);

    // Logs: one file per day in Logs:Directory (default: "logs" next to the app), kept for Logs:RetainDays days.
    // Levels come from the "Serilog" section of appsettings.json. Every line carries the signed-in user.
    builder.Host.UseSerilog((ctx, services, log) =>
    {
        var dir = ctx.Configuration["Logs:Directory"];
        if (string.IsNullOrWhiteSpace(dir)) dir = Path.Combine(ctx.HostingEnvironment.ContentRootPath, "logs");
        log.ReadFrom.Configuration(ctx.Configuration)
            .ReadFrom.Services(services)
            .Enrich.FromLogContext()
            .Enrich.WithProperty("User", "-") // outside a request (startup, background jobs)
            .WriteTo.File(Path.Combine(dir, "costcast-.log"),
                rollingInterval: RollingInterval.Day,
                retainedFileCountLimit: ctx.Configuration.GetValue("Logs:RetainDays", 30),
                fileSizeLimitBytes: 50L * 1024 * 1024, rollOnFileSizeLimit: true, shared: true,
                outputTemplate: "{Timestamp:yyyy-MM-dd HH:mm:ss.fff zzz} [{Level:u3}] {User} {SourceContext}: {Message:lj}{NewLine}{Exception}");
        if (ctx.HostingEnvironment.IsDevelopment())
            log.WriteTo.Console(outputTemplate: "[{Timestamp:HH:mm:ss} {Level:u3}] {User} {Message:lj}{NewLine}{Exception}");
    });

    builder.Services.AddCostCastInfrastructure(builder.Configuration);
    builder.Services.AddCostCastAuth();
    builder.Services.AddHostedService<NotePublisherService>();
    builder.Services.AddSingleton<CostCast.Infrastructure.AzureDevOps.ISecretProtector, DataProtectionSecretProtector>();
    builder.Services.AddProblemDetails();
    // Sign-in cookies are encrypted with Data Protection keys. On the server they are kept in a folder outside the
    // app (set by the deploy script), so app pool recycles and deploys don't sign everyone out.
    var keysPath = builder.Configuration["DataProtection:KeysPath"];
    if (!string.IsNullOrWhiteSpace(keysPath))
    {
        var dp = builder.Services.AddDataProtection().SetApplicationName("CostCast").PersistKeysToFileSystem(new DirectoryInfo(keysPath));
        if (OperatingSystem.IsWindows()) dp.ProtectKeysWithDpapi();
    }
    // HTTPS-only mode (Security:HttpsOnly, set by deploy-iis.ps1 -CertificateThumbprint): HTTP is redirected to HTTPS,
    // browsers are told to stay on HTTPS, and the sign-in cookie is never sent over HTTP. Without a certificate the
    // site works over HTTP and the login page warns that the connection is not encrypted.
    var httpsOnly = builder.Configuration.GetValue<bool>("Security:HttpsOnly");
    if (httpsOnly)
    {
        builder.Services.AddHttpsRedirection(o => o.HttpsPort = builder.Configuration.GetValue("Security:HttpsPort", 443));
        builder.Services.AddHsts(o => o.MaxAge = TimeSpan.FromDays(180));
        builder.Services.PostConfigure<Microsoft.AspNetCore.Authentication.Cookies.CookieAuthenticationOptions>(
            Microsoft.AspNetCore.Authentication.Cookies.CookieAuthenticationDefaults.AuthenticationScheme,
            o => o.Cookie.SecurePolicy = CookieSecurePolicy.Always);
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
    if (httpsOnly)
    {
        if (!app.Environment.IsDevelopment()) app.UseHsts();
        // The health check stays reachable over HTTP so the deploy script can check the site on the server itself.
        app.UseWhen(ctx => !ctx.Request.Path.StartsWithSegments("/api/health"), b => b.UseHttpsRedirection());
    }
    // Static files (the React app, fonts) are public; the API needs a signed-in user.
    app.UseDefaultFiles();
    app.UseStaticFiles();
    app.UseAuthentication();
    // Everything logged while handling a request names the signed-in user ("-" when nobody).
    app.Use(async (ctx, next) =>
    {
        using (LogContext.PushProperty("User", ctx.User.Identity?.IsAuthenticated == true ? ctx.User.FindFirst("account")?.Value ?? ctx.User.Identity.Name : "-"))
            await next();
    });
    // One line per API call: method, path, status and time. Health checks and the React app's files stay out.
    app.UseSerilogRequestLogging(o =>
    {
        o.MessageTemplate = "{RequestMethod} {RequestPath} → {StatusCode} in {Elapsed:0} ms";
        o.GetLevel = (ctx, _, ex) =>
            ex is not null || ctx.Response.StatusCode >= 500 ? LogEventLevel.Error
            : !ctx.Request.Path.StartsWithSegments("/api") || ctx.Request.Path.StartsWithSegments("/api/health") ? LogEventLevel.Verbose
            : LogEventLevel.Information;
    });
    app.UseAuthorization();

    app.MapGet("/api/health", async (CostCastDbContext db) =>
    {
        var dbOk = await db.Database.CanConnectAsync();
        return Results.Ok(new { status = dbOk ? "ok" : "database unavailable", database = dbOk, time = DateTimeOffset.Now });
    }).AllowAnonymous();
    app.MapAuthEndpoints();
    app.MapAccountEndpoints();
    app.MapReportEndpoints();
    app.MapUserEndpoints();
    app.MapCatalogEndpoints();
    app.MapProjectEndpoints();
    app.MapRevEndpoints();

    // Unknown API addresses answer 404 instead of falling through to the React page.
    app.Map("/api/{**rest}", () => Results.NotFound()).AllowAnonymous();
    // React routes fall back to index.html (public; the app shows the login page when /api/auth/me says 401).
    app.MapFallbackToFile("index.html").AllowAnonymous();

    Log.Information("CostCast starting ({Environment})", app.Environment.EnvironmentName);
    app.Run();
}
catch (Exception ex) when (ex is not HostAbortedException)
{
    // A site that cannot start (bad settings, database down during migration) says why in the log.
    Log.Fatal(ex, "CostCast could not start");
    throw;
}
finally
{
    Log.CloseAndFlush();
}

public partial class Program;
