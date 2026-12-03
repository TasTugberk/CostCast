using CostCast.Domain.Model;
using CostCast.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace CostCast.Infrastructure.Auth;

public enum SignInOutcome { Ok, NotRegistered, Disabled }

public sealed record SignInResult(SignInOutcome Outcome, User? User);

/// <summary>
/// Maps a directory identity to a CostCast user. Only users an admin has added can sign in;
/// accounts listed in Directory:BootstrapAdmins are created as admins on first sign-in.
/// </summary>
public sealed class SignInService(CostCastDbContext db, IOptions<DirectoryOptions> options, TimeProvider clock)
{
    public async Task<SignInResult> ResolveAsync(DirectoryUser who, CancellationToken ct = default)
    {
        var account = User.NormalizeAccount(who.Account);
        var user = await db.Users.FirstOrDefaultAsync(u => u.Account == account, ct);
        var now = clock.GetUtcNow();

        if (user is null)
        {
            var bootstrap = options.Value.BootstrapAdmins.Any(a => User.NormalizeAccount(a) == account);
            if (!bootstrap) return new SignInResult(SignInOutcome.NotRegistered, null);
            user = new User { Account = account, DisplayName = who.DisplayName, Email = who.Email, Roles = UserRoles.Admin, CreatedAt = now };
            db.Users.Add(user);
            db.AuditEntries.Add(new AuditEntry { At = now, Action = "user.bootstrap-admin", Entity = "User", Details = account });
        }
        else if (!user.Active)
        {
            return new SignInResult(SignInOutcome.Disabled, user);
        }

        // The directory is the source of truth for names. A Windows sign-in only knows the account, so it keeps the stored name.
        if (!string.Equals(User.NormalizeAccount(who.DisplayName), account, StringComparison.Ordinal))
            user.DisplayName = who.DisplayName;
        user.Email = who.Email ?? user.Email;
        user.LastSignInAt = now;
        await db.SaveChangesAsync(ct);
        return new SignInResult(SignInOutcome.Ok, user);
    }
}
