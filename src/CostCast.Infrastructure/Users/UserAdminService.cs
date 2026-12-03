using CostCast.Domain.Model;
using CostCast.Infrastructure.Auth;
using CostCast.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace CostCast.Infrastructure.Users;

/// <summary>A rule was broken; the message is shown to the admin as is (Turkish).</summary>
public sealed class UserAdminException(string message) : Exception(message);

public sealed record UserRow(int Id, string Account, string DisplayName, string? Email, UserRoles Roles, bool Active, DateTimeOffset? LastSignInAt);

/// <summary>Admin screen: add users and set their roles. Rules keep at least one active admin and stop admins locking themselves out.</summary>
public sealed class UserAdminService(CostCastDbContext db, IOptions<DirectoryOptions> directory, TimeProvider clock)
{
    public async Task<List<UserRow>> ListAsync(CancellationToken ct = default) =>
        await db.Users.OrderBy(u => u.DisplayName)
            .Select(u => new UserRow(u.Id, u.Account, u.DisplayName, u.Email, u.Roles, u.Active, u.LastSignInAt))
            .ToListAsync(ct);

    public async Task<UserRow> AddAsync(int actorId, string account, string? displayName, UserRoles roles, CancellationToken ct = default)
    {
        var sam = AccountNames.SamAccountName(account ?? "");
        if (sam.Length == 0) throw new UserAdminException("Kullanıcı adını girin (ör. ekaya).");
        if (roles == UserRoles.None) throw new UserAdminException("En az bir rol seçin.");

        var normalized = User.NormalizeAccount(AccountNames.Qualified(directory.Value.Domain, sam));
        if (await db.Users.AnyAsync(u => u.Account == normalized, ct))
            throw new UserAdminException("Bu kullanıcı zaten ekli.");

        var now = clock.GetUtcNow();
        // The real name comes from the directory at the first sign-in; until then show what the admin typed.
        var user = new User { Account = normalized, DisplayName = string.IsNullOrWhiteSpace(displayName) ? sam : displayName.Trim(), Roles = roles, CreatedAt = now };
        db.Users.Add(user);
        Audit(actorId, "user.add", normalized + " · " + roles);
        await db.SaveChangesAsync(ct);
        return ToRow(user);
    }

    public async Task<UserRow> UpdateAsync(int actorId, int userId, UserRoles roles, bool active, CancellationToken ct = default)
    {
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == userId, ct) ?? throw new UserAdminException("Kullanıcı bulunamadı.");
        if (roles == UserRoles.None) throw new UserAdminException("En az bir rol seçin.");

        var losesAdmin = user.Active && user.Roles.HasFlag(UserRoles.Admin) && (!active || !roles.HasFlag(UserRoles.Admin));
        if (losesAdmin && user.Id == actorId)
            throw new UserAdminException("Kendi yönetici yetkinizi kaldıramaz ya da kendinizi pasif yapamazsınız.");
        if (losesAdmin && !await db.Users.AnyAsync(u => u.Id != user.Id && u.Active && (u.Roles & UserRoles.Admin) != 0, ct))
            throw new UserAdminException("En az bir aktif yönetici kalmalı.");

        Audit(actorId, "user.update", $"{user.Account} · {user.Roles}→{roles} · {(user.Active ? "aktif" : "pasif")}→{(active ? "aktif" : "pasif")}");
        user.Roles = roles;
        user.Active = active;
        await db.SaveChangesAsync(ct);
        return ToRow(user);
    }

    private void Audit(int actorId, string action, string details) =>
        db.AuditEntries.Add(new AuditEntry { At = clock.GetUtcNow(), UserId = actorId, Action = action, Entity = "User", Details = details });

    private static UserRow ToRow(User u) => new(u.Id, u.Account, u.DisplayName, u.Email, u.Roles, u.Active, u.LastSignInAt);
}
