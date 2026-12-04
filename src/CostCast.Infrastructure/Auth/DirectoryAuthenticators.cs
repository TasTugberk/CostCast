using System.DirectoryServices.Protocols;
using System.Net;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CostCast.Infrastructure.Auth;

/// <summary>A person confirmed by the directory. Account is DOMAIN\name.</summary>
public sealed record DirectoryUser(string Account, string DisplayName, string? Email);

public sealed class DirectoryUnavailableException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>Checks a username and password against the institution directory. Passwords are never stored.</summary>
public interface IDirectoryAuthenticator
{
    /// <returns>The user, or null when the username or password is wrong.</returns>
    /// <exception cref="DirectoryUnavailableException">The directory could not be reached.</exception>
    Task<DirectoryUser?> ValidateAsync(string userName, string password, CancellationToken ct = default);

    /// <summary>
    /// Name and e-mail of an account that Windows already confirmed (Windows sign-in, no password). Reads the
    /// directory as the app itself: under IIS the server's domain computer account, locally the signed-in user.
    /// </summary>
    /// <returns>The user, or null when the account is not in the directory.</returns>
    /// <exception cref="DirectoryUnavailableException">The directory could not be reached.</exception>
    Task<DirectoryUser?> LookupAsync(string account, CancellationToken ct = default);
}

public static class AccountNames
{
    /// <summary>Accepts "ekaya", "KURUM\ekaya" or "ekaya@kurum.local" and returns the bare account name.</summary>
    public static string SamAccountName(string input)
    {
        var s = input.Trim();
        var slash = s.IndexOf('\\');
        if (slash >= 0) s = s[(slash + 1)..];
        var at = s.IndexOf('@');
        if (at >= 0) s = s[..at];
        return s;
    }

    public static string Qualified(string domain, string userName) => domain + "\\" + SamAccountName(userName);
}

/// <summary>LDAP bind as the user (no service account needed), then reads the user's own display name and e-mail.</summary>
public sealed class LdapDirectoryAuthenticator(IOptions<DirectoryOptions> options, ILogger<LdapDirectoryAuthenticator> log) : IDirectoryAuthenticator
{
    private const int InvalidCredentials = 49;

    public Task<DirectoryUser?> ValidateAsync(string userName, string password, CancellationToken ct = default)
    {
        var o = options.Value;
        var sam = AccountNames.SamAccountName(userName);
        if (sam.Length == 0 || password.Length == 0) return Task.FromResult<DirectoryUser?>(null);

        return Task.Run(() =>
        {
            try
            {
                using var conn = Connect(o, new NetworkCredential(sam, password, o.Domain));
                var entry = Find(conn, o, sam);
                return (DirectoryUser?)new DirectoryUser(AccountNames.Qualified(o.Domain, sam),
                    entry?.Attributes["displayName"]?[0] as string ?? sam, entry?.Attributes["mail"]?[0] as string);
            }
            catch (LdapException ex) when (ex.ErrorCode == InvalidCredentials)
            {
                return null;
            }
            catch (LdapException ex)
            {
                log.LogError(ex, "Directory {Server}:{Port} unavailable", o.Server, o.Port);
                throw new DirectoryUnavailableException("Kurum dizinine ulaşılamadı.", ex);
            }
        }, ct);
    }

    public Task<DirectoryUser?> LookupAsync(string account, CancellationToken ct = default)
    {
        var o = options.Value;
        var sam = AccountNames.SamAccountName(account);
        if (sam.Length == 0) return Task.FromResult<DirectoryUser?>(null);

        return Task.Run(() =>
        {
            try
            {
                using var conn = Connect(o, credential: null); // the app's own Windows identity
                var entry = Find(conn, o, sam);
                return entry is null ? null : (DirectoryUser?)new DirectoryUser(AccountNames.Qualified(o.Domain, sam),
                    entry.Attributes["displayName"]?[0] as string ?? sam, entry.Attributes["mail"]?[0] as string);
            }
            catch (LdapException ex)
            {
                log.LogWarning(ex, "Directory lookup of {Account} on {Server}:{Port} failed", sam, o.Server, o.Port);
                throw new DirectoryUnavailableException("Kurum dizinine ulaşılamadı.", ex);
            }
        }, ct);
    }

    private static LdapConnection Connect(DirectoryOptions o, NetworkCredential? credential)
    {
        var conn = new LdapConnection(new LdapDirectoryIdentifier(o.Server, o.Port))
        {
            AuthType = AuthType.Negotiate,
            Timeout = TimeSpan.FromSeconds(10)
        };
        if (credential is not null) conn.Credential = credential;
        conn.SessionOptions.ProtocolVersion = 3;
        if (o.UseSsl)
        {
            // LDAPS. Domain controllers ask for a client certificate during the TLS handshake; on a machine whose
            // certificate store holds a smart card certificate (e.g. e-imza) Windows still opens a "select a smart
            // card" window, even with this callback. Hence the default is the sealed connection below.
            conn.SessionOptions.SecureSocketLayer = true;
            conn.SessionOptions.QueryClientCertificate = NoClientCertificate;
        }
        else
        {
            // Port 389 signed and encrypted with the Kerberos (or NTLM) session key: the password never travels,
            // the traffic is encrypted, and no certificate is involved. Plain, unencrypted LDAP is never used.
            conn.SessionOptions.Signing = true;
            conn.SessionOptions.Sealing = true;
        }
        try { conn.Bind(); }
        catch { conn.Dispose(); throw; }
        return conn;
    }

    private static SearchResultEntry? Find(LdapConnection conn, DirectoryOptions o, string sam)
    {
        var search = new SearchRequest(o.BaseDn, $"(&(objectClass=user)(sAMAccountName={Escape(sam)}))",
            SearchScope.Subtree, "displayName", "mail");
        var resp = (SearchResponse)conn.SendRequest(search);
        return resp.Entries.Count > 0 ? resp.Entries[0] : null;
    }

    /// <summary>CostCast signs in as the user with Negotiate; it never offers a client certificate.</summary>
    internal static System.Security.Cryptography.X509Certificates.X509Certificate? NoClientCertificate(LdapConnection _, byte[][] __) => null;

    /// <summary>RFC 4515 escaping for search filters.</summary>
    private static string Escape(string s) => s
        .Replace("\\", "\\5c").Replace("*", "\\2a").Replace("(", "\\28").Replace(")", "\\29").Replace("\0", "\\00");
}

/// <summary>Development only: users and passwords from configuration.</summary>
public sealed class DevelopmentDirectoryAuthenticator(IOptions<DirectoryOptions> options) : IDirectoryAuthenticator
{
    public Task<DirectoryUser?> ValidateAsync(string userName, string password, CancellationToken ct = default)
    {
        var o = options.Value;
        var sam = AccountNames.SamAccountName(userName);
        var match = o.DevUsers.FirstOrDefault(u =>
            string.Equals(AccountNames.SamAccountName(u.Account), sam, StringComparison.OrdinalIgnoreCase) && u.Password == password);
        return Task.FromResult(match is null ? null
            : new DirectoryUser(AccountNames.Qualified(o.Domain, match.Account), match.DisplayName, match.Email));
    }

    public Task<DirectoryUser?> LookupAsync(string account, CancellationToken ct = default)
    {
        var o = options.Value;
        var sam = AccountNames.SamAccountName(account);
        var match = o.DevUsers.FirstOrDefault(u => string.Equals(AccountNames.SamAccountName(u.Account), sam, StringComparison.OrdinalIgnoreCase));
        return Task.FromResult(match is null ? null
            : new DirectoryUser(AccountNames.Qualified(o.Domain, match.Account), match.DisplayName, match.Email));
    }
}
