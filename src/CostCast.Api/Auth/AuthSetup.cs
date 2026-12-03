using System.Security.Claims;
using CostCast.Domain.Model;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.Negotiate;
using Microsoft.AspNetCore.Authorization;

namespace CostCast.Api.Auth;

public static class Policies
{
    /// <summary>Team leader or admin (Ekip view, title costs and default rates).</summary>
    public const string TeamLead = "TeamLead";
    public const string Admin = "Admin";
}

public static class AuthSetup
{
    /// <summary>Scheme that asks the browser for the Windows sign-in (Kerberos/NTLM).</summary>
    public const string WindowsScheme = "WindowsSignIn";

    public static IServiceCollection AddCostCastAuth(this IServiceCollection services)
    {
        // Under IIS the Windows sign-in is done by IIS ("Windows" scheme); under Kestrel (development) by the Negotiate handler.
        var underIis = Environment.GetEnvironmentVariable("ASPNETCORE_IIS_PHYSICAL_PATH") is not null;

        services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
            .AddCookie(o =>
            {
                o.Cookie.Name = "costcast.auth";
                o.Cookie.HttpOnly = true;
                o.Cookie.SameSite = SameSiteMode.Strict;
                o.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
                o.ExpireTimeSpan = TimeSpan.FromHours(10);
                o.SlidingExpiration = true;
                // An API answers 401/403 instead of redirecting.
                o.Events.OnRedirectToLogin = ctx => { ctx.Response.StatusCode = StatusCodes.Status401Unauthorized; return Task.CompletedTask; };
                o.Events.OnRedirectToAccessDenied = ctx => { ctx.Response.StatusCode = StatusCodes.Status403Forbidden; return Task.CompletedTask; };
                // The cookie carries the roles from sign-in. Check the user on every request, so a deactivated user is
                // signed out at once and a role change (e.g. admin removed) applies immediately, not after 10 hours.
                o.Events.OnValidatePrincipal = ValidateAsync;
            })
            .AddNegotiate()
            .AddPolicyScheme(WindowsScheme, "Windows oturumu", o =>
                o.ForwardDefaultSelector = _ => underIis ? "Windows" : NegotiateDefaults.AuthenticationScheme);

        services.AddSingleton<LoginThrottle>();
        services.AddAuthorizationBuilder()
            .SetFallbackPolicy(new AuthorizationPolicyBuilder(CookieAuthenticationDefaults.AuthenticationScheme).RequireAuthenticatedUser().Build())
            .AddPolicy(Policies.TeamLead, p => p.RequireRole(nameof(UserRoles.TeamLead), nameof(UserRoles.Admin)))
            .AddPolicy(Policies.Admin, p => p.RequireRole(nameof(UserRoles.Admin)));
        return services;
    }

    private static async Task ValidateAsync(CookieValidatePrincipalContext ctx)
    {
        if (!int.TryParse(ctx.Principal?.FindFirstValue(ClaimTypes.NameIdentifier), out var id)) { ctx.RejectPrincipal(); return; }
        var db = ctx.HttpContext.RequestServices.GetRequiredService<CostCast.Infrastructure.Data.CostCastDbContext>();
        var user = await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.FirstOrDefaultAsync(
            Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.AsNoTracking(db.Users), u => u.Id == id, ctx.HttpContext.RequestAborted);
        if (user is null || !user.Active)
        {
            ctx.RejectPrincipal();
            await ctx.HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            return;
        }
        var fresh = ToPrincipal(user);
        static string Key(ClaimsPrincipal p) => string.Join("|", p.Claims.Where(c => c.Type is ClaimTypes.Role or ClaimTypes.Name or ClaimTypes.Email or "account")
            .Select(c => c.Type + "=" + c.Value).Order());
        if (Key(ctx.Principal!) != Key(fresh))
        {
            ctx.ReplacePrincipal(fresh);
            ctx.ShouldRenew = true;
        }
    }

    public static ClaimsPrincipal ToPrincipal(User user)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new(ClaimTypes.Name, user.DisplayName),
            new("account", user.Account)
        };
        if (!string.IsNullOrEmpty(user.Email)) claims.Add(new Claim(ClaimTypes.Email, user.Email));
        foreach (var role in Enum.GetValues<UserRoles>().Where(r => r != UserRoles.None && user.Roles.HasFlag(r)))
            claims.Add(new Claim(ClaimTypes.Role, role.ToString()));
        return new ClaimsPrincipal(new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme));
    }

    public static int UserId(this ClaimsPrincipal p) => int.Parse(p.FindFirstValue(ClaimTypes.NameIdentifier)!);

    public static Task SignInAsync(HttpContext http, User user) =>
        http.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, ToPrincipal(user));
}
