using System.Security.Claims;
using CostCast.Domain.Model;
using CostCast.Infrastructure.Auth;
using CostCast.Infrastructure.Data;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace CostCast.Api.Auth;

public sealed record LoginRequest(string UserName, string Password);

public sealed record MeResponse(int Id, string Account, string DisplayName, string? Email, string[] Roles);

public sealed record WindowsIdentityResponse(string Account, string DisplayName, bool Registered);

public static class AuthEndpoints
{
    public static void MapAuthEndpoints(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/auth");

        // Who is signed in (401 when nobody).
        g.MapGet("/me", (ClaimsPrincipal user) => Results.Ok(Me(user)));

        // Windows session the browser offers (used by the login page to show "KURUM\ekaya · …").
        g.MapGet("/windows", async (ClaimsPrincipal win, CostCastDbContext db, IOptions<DirectoryOptions> dirOptions, IDirectoryAuthenticator directory, CancellationToken ct) =>
        {
            var account = win.Identity?.Name;
            if (string.IsNullOrEmpty(account)) return Results.Unauthorized();
            var normalized = User.NormalizeAccount(account);
            var known = await db.Users.Where(u => u.Account == normalized).Select(u => new { u.DisplayName, u.Active }).FirstOrDefaultAsync(ct);
            if (known is not null) return Results.Ok(new WindowsIdentityResponse(account, known.DisplayName, known.Active));

            // Not in CostCast yet: an account listed in Directory:BootstrapAdmins is created as admin on its first
            // sign-in (SignInService), so the login page must offer the Windows sign-in for it too.
            var bootstrap = dirOptions.Value.BootstrapAdmins.Any(a => User.NormalizeAccount(a) == normalized);
            var name = account;
            if (bootstrap)
            {
                try { name = (await directory.LookupAsync(account, ct))?.DisplayName ?? account; }
                catch (DirectoryUnavailableException) { }
            }
            return Results.Ok(new WindowsIdentityResponse(account, name, bootstrap));
        }).RequireAuthorization(new AuthorizeAttribute { AuthenticationSchemes = AuthSetup.WindowsScheme });

        // Sign in with the Windows session.
        g.MapPost("/windows", async (HttpContext http, SignInService signIn, IDirectoryAuthenticator directory, ILoggerFactory lf, CancellationToken ct) =>
        {
            var account = http.User.Identity?.Name;
            if (string.IsNullOrEmpty(account)) return Results.Unauthorized();
            // Windows only confirms the account; the name and e-mail come from the directory. If it can't be read,
            // the sign-in still works and the stored name is kept (a new user shows the account until a later sign-in).
            DirectoryUser who = new(account, account, null);
            try
            {
                if (await directory.LookupAsync(account, ct) is { } found) who = new DirectoryUser(account, found.DisplayName, found.Email);
            }
            catch (DirectoryUnavailableException) { }
            catch (Exception ex) { lf.CreateLogger("Auth").LogWarning(ex, "Directory lookup for Windows sign-in of {Account} failed", account); }
            var result = await signIn.ResolveAsync(who, ct);
            return await Finish(http, result, "Windows", account);
        }).RequireAuthorization(new AuthorizeAttribute { AuthenticationSchemes = AuthSetup.WindowsScheme });

        // Sign in with the directory username and password.
        g.MapPost("/login", async (LoginRequest req, HttpContext http, IDirectoryAuthenticator directory, SignInService signIn, LoginThrottle throttle, ILoggerFactory lf, CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(req.UserName) || string.IsNullOrEmpty(req.Password))
                return Problem(400, "Kullanıcı adı ve parolayı girin.");
            var account = AccountNames.SamAccountName(req.UserName);
            var ip = http.Connection.RemoteIpAddress?.ToString() ?? "?";
            if (throttle.WaitFor(account, ip) is { } wait)
            {
                lf.CreateLogger("Auth").LogWarning("Sign-in throttled (password): {Account} from {Ip}", account, ip);
                return Problem(429, $"Çok fazla hatalı deneme. {Math.Max(1, (int)Math.Ceiling(wait.TotalMinutes))} dakika sonra tekrar deneyin ya da Windows oturumuyla girin.");
            }
            DirectoryUser? who;
            try { who = await directory.ValidateAsync(req.UserName, req.Password, ct); }
            catch (DirectoryUnavailableException) { return Problem(503, "Kurum dizinine şu an ulaşılamıyor. Biraz sonra tekrar deneyin ya da sistem yöneticinize başvurun."); }
            if (who is null)
            {
                throttle.Failed(account, ip);
                lf.CreateLogger("Auth").LogWarning("Failed sign-in (password): {Account} from {Ip}", account, ip);
                return Problem(401, "Kullanıcı adı ya da parola hatalı. Art arda hatalı denemelerde hesabınız kurum kuralına göre kilitlenebilir.");
            }
            throttle.Succeeded(account, ip);
            return await Finish(http, await signIn.ResolveAsync(who, ct), "password", who.Account);
        }).AllowAnonymous();

        g.MapPost("/logout", async (HttpContext http) =>
        {
            if (http.User.Identity?.IsAuthenticated == true)
                http.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("Auth").LogInformation("Signed out: {Account}", http.User.FindFirst("account")?.Value ?? http.User.Identity.Name);
            await http.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            return Results.NoContent();
        }).AllowAnonymous();

        // Development only (Development environment AND Development directory): sign in a test user via a link,
        // e.g. /api/auth/dev-login?user=admin&to=/unvanlar. Used for screenshots and quick manual testing.
        var env = app.ServiceProvider.GetRequiredService<IWebHostEnvironment>();
        var dirMode = app.ServiceProvider.GetRequiredService<IOptions<DirectoryOptions>>().Value.Mode;
        if (env.IsDevelopment() && string.Equals(dirMode, "Development", StringComparison.OrdinalIgnoreCase))
        {
            g.MapGet("/dev-login", async (string user, string? to, HttpContext http, IOptions<DirectoryOptions> o, SignInService signIn, CancellationToken ct) =>
            {
                var dev = o.Value.DevUsers.FirstOrDefault(u => string.Equals(u.Account, user, StringComparison.OrdinalIgnoreCase));
                if (dev is null) return Results.NotFound();
                var result = await signIn.ResolveAsync(new DirectoryUser(AccountNames.Qualified(o.Value.Domain, dev.Account), dev.DisplayName, dev.Email), ct);
                if (result.Outcome != SignInOutcome.Ok) return Results.Problem(detail: result.Outcome.ToString(), statusCode: 403);
                http.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("Auth").LogInformation("Signed in (development link): {Account}", result.User!.Account);
                await AuthSetup.SignInAsync(http, result.User!);
                // Only paths on this site: "//host" and "/\host" are treated by browsers as other sites.
                var local = to is { Length: > 0 } && to[0] == '/' && (to.Length == 1 || (to[1] != '/' && to[1] != '\\'));
                return Results.Redirect(local ? to! : "/");
            }).AllowAnonymous();
        }

        // Login page options (whether the Windows button is offered).
        g.MapGet("/options", (IOptions<DirectoryOptions> o) => Results.Ok(new { domain = o.Value.Domain, windowsSignIn = true }))
            .AllowAnonymous();
    }

    private static async Task<IResult> Finish(HttpContext http, SignInResult result, string method, string account)
    {
        var log = http.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("Auth");
        switch (result.Outcome)
        {
            case SignInOutcome.NotRegistered:
                log.LogWarning("Sign-in refused ({Method}): {Account} is not registered in CostCast", method, account);
                return Problem(403, "Hesabınız CostCast'te tanımlı değil. Sistem yöneticinize başvurun.");
            case SignInOutcome.Disabled:
                log.LogWarning("Sign-in refused ({Method}): {Account} is disabled", method, account);
                return Problem(403, "Hesabınız kapatılmış. Sistem yöneticinize başvurun.");
            default:
                log.LogInformation("Signed in ({Method}): {Account}", method, result.User!.Account);
                await AuthSetup.SignInAsync(http, result.User!);
                return Results.Ok(Me(AuthSetup.ToPrincipal(result.User!)));
        }
    }

    private static MeResponse Me(ClaimsPrincipal p) => new(
        p.UserId(), p.FindFirstValue("account") ?? "", p.Identity?.Name ?? "", p.FindFirstValue(ClaimTypes.Email),
        p.FindAll(ClaimTypes.Role).Select(c => c.Value).ToArray());

    private static IResult Problem(int status, string message) => Results.Problem(detail: message, statusCode: status);
}
