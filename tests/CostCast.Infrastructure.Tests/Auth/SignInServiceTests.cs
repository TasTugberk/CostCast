using CostCast.Domain.Model;
using CostCast.Infrastructure.Auth;
using CostCast.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace CostCast.Infrastructure.Tests.Auth;

public class SignInServiceTests
{
    private static CostCastDbContext NewDb() =>
        new(new DbContextOptionsBuilder<CostCastDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    private static SignInService Service(CostCastDbContext db, params string[] bootstrapAdmins) =>
        new(db, Options.Create(new DirectoryOptions { BootstrapAdmins = [.. bootstrapAdmins] }), TimeProvider.System);

    [Fact]
    public async Task Unknown_accounts_cannot_sign_in()
    {
        using var db = NewDb();
        var r = await Service(db).ResolveAsync(new DirectoryUser("KURUM\\yabanci", "Yabancı", null));

        Assert.Equal(SignInOutcome.NotRegistered, r.Outcome);
        Assert.Empty(db.Users);
    }

    [Fact]
    public async Task Bootstrap_admin_is_created_on_first_sign_in()
    {
        using var db = NewDb();
        var r = await Service(db, "KURUM\\costcast.admin").ResolveAsync(new DirectoryUser("kurum\\COSTCAST.ADMIN", "Yönetici", "y@kurum.local"));

        Assert.Equal(SignInOutcome.Ok, r.Outcome);
        var u = Assert.Single(db.Users);
        Assert.Equal("kurum\\costcast.admin", u.Account);
        Assert.Equal(UserRoles.Admin, u.Roles);
        Assert.Single(db.AuditEntries);
    }

    [Fact]
    public async Task Disabled_users_are_refused()
    {
        using var db = NewDb();
        db.Users.Add(new User { Account = "kurum\\ekaya", DisplayName = "E. Kaya", Roles = UserRoles.ProjectManager, Active = false });
        await db.SaveChangesAsync();

        var r = await Service(db).ResolveAsync(new DirectoryUser("KURUM\\ekaya", "E. Kaya", null));
        Assert.Equal(SignInOutcome.Disabled, r.Outcome);
    }

    [Fact]
    public async Task Directory_name_updates_but_windows_sign_in_keeps_it()
    {
        using var db = NewDb();
        db.Users.Add(new User { Account = "kurum\\ekaya", DisplayName = "eski ad", Roles = UserRoles.ProjectManager });
        await db.SaveChangesAsync();
        var svc = Service(db);

        await svc.ResolveAsync(new DirectoryUser("KURUM\\ekaya", "Elif Kaya", "ekaya@kurum.local"));
        Assert.Equal("Elif Kaya", db.Users.Single().DisplayName);

        // Windows sign-in only knows the account name.
        var r = await svc.ResolveAsync(new DirectoryUser("KURUM\\ekaya", "KURUM\\ekaya", null));
        Assert.Equal(SignInOutcome.Ok, r.Outcome);
        Assert.Equal("Elif Kaya", db.Users.Single().DisplayName);
        Assert.Equal("ekaya@kurum.local", db.Users.Single().Email);
        Assert.NotNull(db.Users.Single().LastSignInAt);
    }

    [Theory]
    [InlineData("ekaya", "ekaya")]
    [InlineData("KURUM\\ekaya", "ekaya")]
    [InlineData("ekaya@kurum.local", "ekaya")]
    [InlineData("  ekaya ", "ekaya")]
    public void Sign_in_names_accept_all_usual_forms(string input, string expected) =>
        Assert.Equal(expected, AccountNames.SamAccountName(input));

    [Fact]
    public async Task Development_directory_checks_configured_passwords()
    {
        var opts = Options.Create(new DirectoryOptions
        {
            Domain = "KURUM",
            DevUsers = [new DevUser { Account = "ekaya", DisplayName = "E. Kaya", Password = "dev-pm" }]
        });
        var dir = new DevelopmentDirectoryAuthenticator(opts);

        Assert.Null(await dir.ValidateAsync("ekaya", "yanlis"));
        var ok = await dir.ValidateAsync("KURUM\\EKAYA", "dev-pm");
        Assert.Equal("KURUM\\ekaya", ok!.Account);
        Assert.Equal("E. Kaya", ok.DisplayName);

        // Windows sign-in: the account is already confirmed, only the name is looked up.
        Assert.Equal("E. Kaya", (await dir.LookupAsync("KURUM\\ekaya"))!.DisplayName);
        Assert.Null(await dir.LookupAsync("KURUM\\yok"));
    }
}
