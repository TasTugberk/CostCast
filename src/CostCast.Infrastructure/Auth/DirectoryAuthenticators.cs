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
                using var conn = new LdapConnection(new LdapDirectoryIdentifier(o.Server, o.Port))
                {
                    AuthType = AuthType.Negotiate,
                    Credential = new NetworkCredential(sam, password, o.Domain),
                    Timeout = TimeSpan.FromSeconds(10)
                };
                conn.SessionOptions.ProtocolVersion = 3;
                conn.SessionOptions.SecureSocketLayer = o.UseSsl;
                // Domain controllers may ask for a client certificate during the TLS handshake. Without this callback
                // Windows answers by opening a "select a smart card" window on the machine running CostCast.
                conn.SessionOptions.QueryClientCertificate = NoClientCertificate;
                conn.Bind();

                var search = new SearchRequest(o.BaseDn, $"(&(objectClass=user)(sAMAccountName={Escape(sam)}))",
                    SearchScope.Subtree, "displayName", "mail");
                var resp = (SearchResponse)conn.SendRequest(search);
                var entry = resp.Entries.Count > 0 ? resp.Entries[0] : null;
                var display = entry?.Attributes["displayName"]?[0] as string ?? sam;
                var mail = entry?.Attributes["mail"]?[0] as string;
                return (DirectoryUser?)new DirectoryUser(AccountNames.Qualified(o.Domain, sam), display, mail);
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
}
