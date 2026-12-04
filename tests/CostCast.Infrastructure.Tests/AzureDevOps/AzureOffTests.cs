using CostCast.Domain.Model;
using CostCast.Infrastructure.AzureDevOps;
using CostCast.Infrastructure.Data;
using CostCast.Infrastructure.Projects;
using CostCast.Infrastructure.Revs;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace CostCast.Infrastructure.Tests.AzureDevOps;

/// <summary>Azure DevOps off (Enabled false, no sample data): nothing pretends to be in Azure DevOps.</summary>
public class AzureOffTests
{
    [Fact]
    public async Task With_Azure_DevOps_off_there_are_no_projects_and_notes_are_not_published()
    {
        var db = new CostCastDbContext(new DbContextOptionsBuilder<CostCastDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        db.Database.EnsureCreated();
        var options = Options.Create(new AzureDevOpsOptions());
        var off = new DisabledAzureDevOpsClient(options);
        var clock = new Revs.FixedClock(new DateTimeOffset(2026, 12, 4, 9, 0, 0, TimeSpan.Zero));
        var u = new User { Account = "kurum\\ekaya", DisplayName = "E. Kaya", Roles = UserRoles.ProjectManager };
        db.Users.Add(u);
        db.SaveChanges();
        var kaya = new Actor(u.Id, UserRoles.ProjectManager);

        Assert.False(off.Available);
        Assert.Empty(await off.ListProjectsAsync());

        var projects = new ProjectService(db, new RevCalculator(db), clock);
        var pid = await projects.CreateAsync(kaya, new NewProject("P", "M", new DateOnly(2027, 1, 1), 24, [u.Id], [1], RevKind.Contract, null, null));
        var revs = new RevService(db, off, clock);

        // A note asked to be published stays in CostCast only.
        await revs.AddNoteAsync(kaya, pid, 0, "Toplantı", publish: true);
        Assert.Equal(PublishState.NotRequested, db.Notes.Single().PublishState);

        // Even a note left waiting from before (e.g. a project linked earlier) is not sent anywhere.
        var project = db.Projects.Single();
        project.AzureDevOpsProject = "ESKI-BAGLANTI";
        db.Notes.Single().PublishState = PublishState.Pending;
        await db.SaveChangesAsync();
        var tokens = new AzureTokenService(db, new PlainProtector(), off, options, TimeProvider.System);
        Assert.Equal(0, await new NotePublisher(db, off, tokens, options, NullLogger<NotePublisher>.Instance).PublishPendingAsync());
        Assert.Equal(PublishState.Pending, db.Notes.Single().PublishState);
        Assert.Null(db.Notes.Single().AzureWorkItemId);
    }
}
