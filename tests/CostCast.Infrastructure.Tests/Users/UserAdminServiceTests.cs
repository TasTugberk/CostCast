using CostCast.Domain.Model;
using CostCast.Infrastructure.Auth;
using CostCast.Infrastructure.Data;
using CostCast.Infrastructure.Users;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace CostCast.Infrastructure.Tests.Users;

public class UserAdminServiceTests
{
    private readonly CostCastDbContext _db =
        new(new DbContextOptionsBuilder<CostCastDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    private UserAdminService Svc() => new(_db, Options.Create(new DirectoryOptions { Domain = "KURUM" }), TimeProvider.System);

    private int AddAdmin(string account = "kurum\\admin")
    {
        var u = new User { Account = account, DisplayName = "Yönetici", Roles = UserRoles.Admin };
        _db.Users.Add(u);
        _db.SaveChanges();
        return u.Id;
    }

    [Fact]
    public async Task Adds_user_with_domain_and_lower_case_account()
    {
        var admin = AddAdmin();
        var row = await Svc().AddAsync(admin, "EKaya", "E. Kaya", UserRoles.ProjectManager);

        Assert.Equal("kurum\\ekaya", row.Account);
        Assert.Equal("E. Kaya", row.DisplayName);
        Assert.Equal(UserRoles.ProjectManager, row.Roles);
        Assert.Contains(_db.AuditEntries, a => a.Action == "user.add" && a.UserId == admin);
    }

    [Theory]
    [InlineData("ekaya")]
    [InlineData("KURUM\\ekaya")]
    [InlineData("ekaya@kurum.local")]
    public async Task Same_person_cannot_be_added_twice(string secondForm)
    {
        var admin = AddAdmin();
        await Svc().AddAsync(admin, "ekaya", null, UserRoles.ProjectManager);

        var ex = await Assert.ThrowsAsync<UserAdminException>(() => Svc().AddAsync(admin, secondForm, null, UserRoles.TeamLead));
        Assert.Equal("Bu kullanıcı zaten ekli.", ex.Message);
    }

    [Fact]
    public async Task A_role_is_required()
    {
        var admin = AddAdmin();
        await Assert.ThrowsAsync<UserAdminException>(() => Svc().AddAsync(admin, "ekaya", null, UserRoles.None));
    }

    [Fact]
    public async Task Admin_cannot_lock_themselves_out()
    {
        var admin = AddAdmin();
        AddAdmin("kurum\\ikinci");

        var ex = await Assert.ThrowsAsync<UserAdminException>(() => Svc().UpdateAsync(admin, admin, UserRoles.ProjectManager, true));
        Assert.Contains("Kendi yönetici yetkinizi", ex.Message);
        await Assert.ThrowsAsync<UserAdminException>(() => Svc().UpdateAsync(admin, admin, UserRoles.Admin, false));
    }

    [Fact]
    public async Task Last_active_admin_stays()
    {
        var admin = AddAdmin();
        var other = await Svc().AddAsync(admin, "ademir", null, UserRoles.Admin | UserRoles.TeamLead);
        // Two admins: one may be demoted…
        await Svc().UpdateAsync(other.Id, admin, UserRoles.TeamLead, true);

        // …but not the last one.
        var ex = await Assert.ThrowsAsync<UserAdminException>(() => Svc().UpdateAsync(admin, other.Id, UserRoles.TeamLead, true));
        Assert.Equal("En az bir aktif yönetici kalmalı.", ex.Message);
    }

    [Fact]
    public async Task Users_can_be_deactivated_and_given_several_roles()
    {
        var admin = AddAdmin();
        var pm = await Svc().AddAsync(admin, "ekaya", null, UserRoles.ProjectManager);

        var row = await Svc().UpdateAsync(admin, pm.Id, UserRoles.ProjectManager | UserRoles.TeamLead, false);
        Assert.False(row.Active);
        Assert.Equal(UserRoles.ProjectManager | UserRoles.TeamLead, row.Roles);
    }
}
