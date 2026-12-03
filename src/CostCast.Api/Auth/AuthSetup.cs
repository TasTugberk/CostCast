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
            })
            .AddNegotiate()
            .AddPolicyScheme(WindowsScheme, "Windows oturumu", o =>
                o.ForwardDefaultSelector = _ => underIis ? "Windows" : NegotiateDefaults.AuthenticationScheme);

        services.AddAuthorizationBuilder()
            .SetFallbackPolicy(new AuthorizationPolicyBuilder(CookieAuthenticationDefaults.AuthenticationScheme).RequireAuthenticatedUser().Build())
            .AddPolicy(Policies.TeamLead, p => p.RequireRole(nameof(UserRoles.TeamLead), nameof(UserRoles.Admin)))
            .AddPolicy(Policies.Admin, p => p.RequireRole(nameof(UserRoles.Admin)));
        return services;
    }

    public static ClaimsPrincipal ToPrincipal(User user)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new(ClaimTypes.Name, user.DisplayName),
            new("account", user.Account)
        };
        foreach (var role in Enum.GetValues<UserRoles>().Where(r => r != UserRoles.None && user.Roles.HasFlag(r)))
            claims.Add(new Claim(ClaimTypes.Role, role.ToString()));
        return new ClaimsPrincipal(new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme));
    }

    public static int UserId(this ClaimsPrincipal p) => int.Parse(p.FindFirstValue(ClaimTypes.NameIdentifier)!);

    public static Task SignInAsync(HttpContext http, User user) =>
        http.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, ToPrincipal(user));
}
