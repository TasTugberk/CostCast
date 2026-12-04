namespace CostCast.Infrastructure.Auth;

/// <summary>
/// Everything about the institution directory, in ONE place: the "Directory" section of appsettings.json
/// (or environment variables such as Directory__Server on the server). Change these values only here.
/// </summary>
public sealed class DirectoryOptions
{
    public const string Section = "Directory";

    /// <summary>"Ldap" = real directory. "Development" = test users from <see cref="DevUsers"/> (never in production).</summary>
    public string Mode { get; set; } = "Ldap";

    /// <summary>Windows (NetBIOS) domain shown in accounts, e.g. KURUM → KURUM\ekaya. Placeholder until IT confirms.</summary>
    public string Domain { get; set; } = "KURUM";

    /// <summary>DNS domain, used for user@domain sign-in names.</summary>
    public string DnsDomain { get; set; } = "kurum.local";

    /// <summary>Directory (LDAP) server host name. Placeholder until IT confirms.</summary>
    public string Server { get; set; } = "ldap.kurum.local";

    /// <summary>389 with <see cref="UseSsl"/> false (default), 636 with true.</summary>
    public int Port { get; set; } = 389;

    /// <summary>
    /// false (default): port 389, signed and encrypted with Kerberos; the password never travels and no certificate is
    /// needed. true: LDAPS (TLS on 636); needs a certificate on the domain controller, and on a machine with a smart
    /// card certificate (e-imza) Windows asks for the card on every connection. Unencrypted LDAP is never used.
    /// </summary>
    public bool UseSsl { get; set; }

    /// <summary>Where user accounts are searched, e.g. DC=kurum,DC=local. Placeholder until IT confirms.</summary>
    public string BaseDn { get; set; } = "DC=kurum,DC=local";

    /// <summary>Accounts that become admins on their first sign-in (so the first admin can assign roles).</summary>
    public List<string> BootstrapAdmins { get; set; } = [];

    /// <summary>Only for Mode = Development.</summary>
    public List<DevUser> DevUsers { get; set; } = [];
}

public sealed class DevUser
{
    public string Account { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public string Password { get; set; } = "";
    public string? Email { get; set; }
}
