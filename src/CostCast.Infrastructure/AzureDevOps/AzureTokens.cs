using CostCast.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace CostCast.Infrastructure.AzureDevOps;

/// <summary>Encrypts secrets stored in the database (implemented with ASP.NET Data Protection in the site).</summary>
public interface ISecretProtector
{
    string Protect(string plain);
    /// <summary>Null when the value cannot be decrypted (for example the keys were lost): the user enters it again.</summary>
    string? Unprotect(string protectedValue);
}

public sealed record AzureTokenStatus(
    bool Enabled, bool PerUser, bool HasToken, DateTimeOffset? SetAt, DateOnly? ExpiresOn, string? Error, string TokensPageUrl, bool Verified);

public sealed class AzureTokenException(string message) : Exception(message);

/// <summary>
/// Each user's own Azure DevOps personal access token ("UserPat" mode). The token is checked against the server
/// before it is saved, stored encrypted, and never returned to the browser.
/// </summary>
public sealed class AzureTokenService(CostCastDbContext db, ISecretProtector protector, IAzureDevOpsClient azure, IOptions<AzureDevOpsOptions> options, TimeProvider clock)
{
    private AzureDevOpsOptions O => options.Value;

    public async Task<AzureTokenStatus> StatusAsync(int userId, CancellationToken ct = default)
    {
        var u = await db.Users.AsNoTracking().FirstAsync(x => x.Id == userId, ct);
        return new AzureTokenStatus(O.Enabled, O.PerUser, u.AzureToken is not null, u.AzureTokenSetAt, u.AzureTokenExpiresOn, u.AzureTokenError, O.TokensPageUrl, O.Enabled);
    }

    /// <summary>Checks the token against Azure DevOps Server (when the connection is on) and saves it encrypted.</summary>
    public async Task SetAsync(int userId, string token, DateOnly? expiresOn, CancellationToken ct = default)
    {
        token = (token ?? "").Trim();
        if (token.Length is < 20 or > 200 || token.Any(char.IsWhiteSpace)) throw new AzureTokenException("Bu bir Azure DevOps anahtarına benzemiyor. Anahtarı oluşturduğunuz sayfadan tamamını kopyalayın.");
        if (expiresOn is { } e && e < DateOnly.FromDateTime(clock.GetLocalNow().DateTime)) throw new AzureTokenException("Son kullanma tarihi geçmiş bir anahtar girilemez.");
        if (O.Enabled)
        {
            try { await azure.ListProjectsAsync(token, ct); }
            catch (AzureDevOpsException ex) { throw new AzureTokenException(ex.TokenRejected ? "Azure DevOps bu anahtarı kabul etmedi. Süresini ve kapsamlarını (Work Items: Read & write, Project and Team: Read) kontrol edin." : ex.Message); }
        }
        var u = await db.Users.FirstAsync(x => x.Id == userId, ct);
        u.AzureToken = protector.Protect(token);
        u.AzureTokenSetAt = clock.GetUtcNow();
        u.AzureTokenExpiresOn = expiresOn;
        u.AzureTokenError = null;
        await NotePublisher.RetryAuthorAsync(db, userId, ct); // notes refused with the old token are tried again
        await db.SaveChangesAsync(ct);
    }

    public async Task ClearAsync(int userId, CancellationToken ct = default)
    {
        var u = await db.Users.FirstAsync(x => x.Id == userId, ct);
        (u.AzureToken, u.AzureTokenSetAt, u.AzureTokenExpiresOn, u.AzureTokenError) = (null, null, null, null);
        await db.SaveChangesAsync(ct);
    }

    /// <summary>The user's token in plain text for one call, or null when none is usable.</summary>
    public async Task<string?> TokenAsync(int userId, CancellationToken ct = default)
    {
        var u = await db.Users.AsNoTracking().Where(x => x.Id == userId).Select(x => new { x.AzureToken, x.AzureTokenError }).FirstOrDefaultAsync(ct);
        if (u?.AzureToken is null || u.AzureTokenError is not null) return null;
        var plain = protector.Unprotect(u.AzureToken);
        if (plain is null) await MarkRejectedAsync(userId, "Kayıtlı anahtar okunamadı (sunucu anahtarları değişmiş olabilir). Anahtarınızı yeniden girin.", ct);
        return plain;
    }

    /// <summary>Azure refused the token: stop using it until the user enters a new one.</summary>
    public async Task MarkRejectedAsync(int userId, string message, CancellationToken ct = default)
    {
        var u = await db.Users.FirstAsync(x => x.Id == userId, ct);
        u.AzureTokenError = message.Length > 300 ? message[..300] : message;
        await db.SaveChangesAsync(ct);
    }
}
