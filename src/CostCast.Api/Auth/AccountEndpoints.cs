using System.Security.Claims;
using System.Security.Cryptography;
using CostCast.Infrastructure.AzureDevOps;
using Microsoft.AspNetCore.DataProtection;

namespace CostCast.Api.Auth;

/// <summary>Secrets in the database are encrypted with the site's Data Protection keys (DPAPI-protected on the server).</summary>
public sealed class DataProtectionSecretProtector(IDataProtectionProvider provider) : ISecretProtector
{
    private readonly IDataProtector _p = provider.CreateProtector("CostCast.AzureDevOps.UserToken.v1");

    public string Protect(string plain) => _p.Protect(plain);

    public string? Unprotect(string protectedValue)
    {
        try { return _p.Unprotect(protectedValue); }
        catch (CryptographicException) { return null; }
    }
}

public sealed record SetTokenRequest(string Token, DateOnly? ExpiresOn);

/// <summary>Hesabım: the signed-in user's own settings (for now: their Azure DevOps token).</summary>
public static class AccountEndpoints
{
    public static void MapAccountEndpoints(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/me/azure");
        g.MapGet("", async (ClaimsPrincipal me, AzureTokenService s, CancellationToken ct) => Results.Ok(await s.StatusAsync(me.UserId(), ct)));
        g.MapPut("", async (SetTokenRequest req, ClaimsPrincipal me, AzureTokenService s, ILoggerFactory lf, CancellationToken ct) =>
        {
            try { await s.SetAsync(me.UserId(), req.Token, req.ExpiresOn, ct); }
            catch (AzureTokenException ex) { return Results.Problem(detail: ex.Message, statusCode: 400); }
            lf.CreateLogger("Auth").LogInformation("Azure DevOps token saved (expires {ExpiresOn})", req.ExpiresOn?.ToString("yyyy-MM-dd") ?? "not given");
            return Results.Ok(await s.StatusAsync(me.UserId(), ct));
        });
        g.MapDelete("", async (ClaimsPrincipal me, AzureTokenService s, ILoggerFactory lf, CancellationToken ct) =>
        {
            await s.ClearAsync(me.UserId(), ct);
            lf.CreateLogger("Auth").LogInformation("Azure DevOps token removed");
            return Results.NoContent();
        });
    }
}
