using CostCast.Domain.Model;
using CostCast.Infrastructure.AzureDevOps;
using CostCast.Infrastructure.Data;
using CostCast.Infrastructure.Projects;
using CostCast.Infrastructure.Revs;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace CostCast.Infrastructure.Tests.Revs;

/// <summary>Scenarios from the code review (2026-12-03), each one a bug that existed before.</summary>
public class ReviewFixTests
{
    private static readonly byte[] Docx = [(byte)'P', (byte)'K', 3, 4, 1, 2, 3];
    private readonly CostCastDbContext _db;
    private readonly FixedClock _clock = new(new DateTimeOffset(2026, 12, 3, 9, 0, 0, TimeSpan.Zero));
    private readonly RevService _revs;
    private readonly ProjectService _projects;
    private readonly Actor _kaya;
    private readonly int _pid;

    public ReviewFixTests()
    {
        _db = new(new DbContextOptionsBuilder<CostCastDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        _db.Database.EnsureCreated();
        _revs = new RevService(_db, new FakeAzureDevOpsClient(Options.Create(new AzureDevOpsOptions())), _clock);
        _projects = new ProjectService(_db, new RevCalculator(_db), _clock);
        var u = new User { Account = "kurum\\ekaya", DisplayName = "E. Kaya", Roles = UserRoles.ProjectManager };
        _db.Users.Add(u);
        _db.SaveChanges();
        _kaya = new Actor(u.Id, UserRoles.ProjectManager);
        _pid = _projects.CreateAsync(_kaya, new NewProject("P", "M", new DateOnly(2027, 1, 1), 24, [u.Id], [1], RevKind.Contract, null, null)).Result;
    }

    private static PersonnelLineDto Line(int titleId) => new(null, 1, titleId, 1, 0, 12, 100, null);

    /// <summary>A newer table (1 Oca 2027) with a title that the Rev's table (1 Tem 2026) doesn't have.</summary>
    private (int TableId, int TitleId) AddNewerTableWithNewTitle(DateOnly from, string titleName)
    {
        var title = new Title { Name = titleName, SortOrder = 99 };
        _db.Titles.Add(title);
        _db.SaveChanges();
        var latest = _db.TitleCostTables.Include(t => t.Entries).OrderByDescending(t => t.EffectiveFrom).First();
        var table = new TitleCostTable { EffectiveFrom = from, SavedAt = _clock.GetUtcNow() };
        table.Entries.AddRange(latest.Entries.Select(e => new TitleCostEntry { TitleId = e.TitleId, MonthlyCost = e.MonthlyCost * 1.1m }));
        table.Entries.Add(new TitleCostEntry { TitleId = title.Id, MonthlyCost = 150_000m });
        _db.TitleCostTables.Add(table);
        _db.SaveChanges();
        return (table.Id, title.Id);
    }

    [Fact]
    public async Task A_title_without_a_cost_in_the_revs_table_is_refused_and_old_bad_lines_dont_break_lists()
    {
        var (_, newTitle) = AddNewerTableWithNewTitle(new DateOnly(2027, 1, 1), "Proje Uzmanı");
        var rev = await _revs.GetAsync(_kaya, _pid, 0);

        var ex = await Assert.ThrowsAsync<RevException>(() => _revs.SaveCostAsync(_kaya, _pid, 0, new SaveCostRequest(rev.Version, [Line(newTitle)], [])));
        Assert.Contains("\"Proje Uzmanı\" unvanının bu Rev'in unvan maliyetlerinde", ex.Message);

        // A line saved before this check existed: the Rev, the project list and the team view still work.
        await _revs.SaveCostAsync(_kaya, _pid, 0, new SaveCostRequest(rev.Version, [Line(2)], []));
        var stored = _db.Revs.Include(r => r.PersonnelLines).Single();
        stored.PersonnelLines.Add(new PersonnelLine { UnitId = 1, TitleId = newTitle, People = 1, StartMonth = 0, Months = 12, SortOrder = 1 });
        await _db.SaveChangesAsync();
        var detail = await _revs.GetAsync(_kaya, _pid, 0);
        Assert.Equal(2, detail.Personnel.Count);
        Assert.Equal(0m, detail.Cost.Rows[1].Cost);
        Assert.Single(await _projects.ListAsync(_kaya));
        // After switching to the newer table, the title has a cost.
        await _revs.DecideTitleCostsAsync(_kaya, _pid, 0, useNew: true);
        Assert.True((await _revs.GetAsync(_kaya, _pid, 0)).Cost.Rows[1].Cost > 0);
    }

    [Fact]
    public async Task A_title_cost_decision_holds_for_its_table_only_and_keeping_restores_the_old_costs()
    {
        var rev0 = await _revs.GetAsync(_kaya, _pid, 0);
        var original = rev0.Assumptions.TitleCostTableId;
        var (t2, _) = AddNewerTableWithNewTitle(new DateOnly(2027, 1, 1), "Yeni 1");

        Assert.Null((await _revs.GetAsync(_kaya, _pid, 0)).TitleCostUpdate!.Decided);
        await _revs.DecideTitleCostsAsync(_kaya, _pid, 0, useNew: true);
        var after = await _revs.GetAsync(_kaya, _pid, 0);
        Assert.Equal(t2, after.Assumptions.TitleCostTableId);
        Assert.True(after.TitleCostUpdate!.Decided);

        // "Keep the old costs" really goes back to them (it only changed the label before).
        await _revs.DecideTitleCostsAsync(_kaya, _pid, 0, useNew: false);
        after = await _revs.GetAsync(_kaya, _pid, 0);
        Assert.Equal(original, after.Assumptions.TitleCostTableId);
        Assert.False(after.TitleCostUpdate!.Decided);

        // An even newer table: the earlier decision doesn't cover it, so the Rev asks again before sending.
        var (t3, _) = AddNewerTableWithNewTitle(new DateOnly(2027, 7, 1), "Yeni 2");
        after = await _revs.GetAsync(_kaya, _pid, 0);
        Assert.Equal(t3, after.TitleCostUpdate!.NewTableId);
        Assert.Null(after.TitleCostUpdate.Decided);
        Assert.False(after.Checklist.Single(s => s.Key == "title-costs").Done);
    }

    [Fact]
    public async Task Sending_freezes_exactly_what_the_user_checked()
    {
        var r = await _revs.GetAsync(_kaya, _pid, 0);
        await _revs.SaveCostAsync(_kaya, _pid, 0, new SaveCostRequest(r.Version, [Line(2)], []));
        await _revs.UploadAsync(_kaya, _pid, 0, DocumentKind.ClientContract, "a.docx", "x", Docx);
        await _revs.UploadAsync(_kaya, _pid, 0, DocumentKind.OurContract, "b.docx", "x", Docx);
        await _revs.GenerateOfferLetterAsync(_kaya, _pid, 0);
        var seen = (await _revs.GetAsync(_kaya, _pid, 0)).Version;

        // Another PM changed the Rev after this page was loaded, so the page's version is old. (The in-memory database
        // doesn't advance PostgreSQL's xmin version, so the old version is simulated; checked on PostgreSQL separately.)
        var ex = await Assert.ThrowsAsync<RevException>(() => _revs.SendAsync(_kaya, _pid, 0, new DateOnly(2026, 12, 3), seen + 1));
        Assert.Equal(409, ex.Status);
        Assert.Equal(RevStatus.Draft, (await _revs.GetAsync(_kaya, _pid, 0)).Status);

        await _revs.SendAsync(_kaya, _pid, 0, new DateOnly(2026, 12, 3), (await _revs.GetAsync(_kaya, _pid, 0)).Version);
        Assert.Equal(RevStatus.Sent, (await _revs.GetAsync(_kaya, _pid, 0)).Status);
    }

    [Fact]
    public async Task A_revs_raises_have_a_percent_per_month_and_change_the_offer()
    {
        var r = await _revs.GetAsync(_kaya, _pid, 0);
        Assert.Equal([12m, 0, 0, 0, 0, 0, 12m, 0, 0, 0, 0, 0], r.Assumptions.SalaryRaises); // from the default rates
        await _revs.SaveCostAsync(_kaya, _pid, 0, new SaveCostRequest(r.Version, [Line(2)], []));
        r = await _revs.GetAsync(_kaya, _pid, 0);
        var before = r.Cost.Offer;
        var a = r.Assumptions;
        SaveAssumptionsRequest Req(uint v, List<decimal> raises) => new(v, null, null, null, raises, a.PriceIncreasePercent,
            a.KurumPayiPercent, a.TolerancePercent, a.UsdRate, a.UsdRateDate);

        // Ocak %10, Temmuz %8 instead of %12 twice: lower raises, a lower offer.
        await _revs.SaveAssumptionsAsync(_kaya, _pid, 0, Req(r.Version, [10m, 0, 0, 0, 0, 0, 8m, 0, 0, 0, 0, 0]));
        r = await _revs.GetAsync(_kaya, _pid, 0);
        Assert.Equal([10m, 0, 0, 0, 0, 0, 8m, 0, 0, 0, 0, 0], r.Assumptions.SalaryRaises);
        Assert.True(r.Cost.Offer < before);

        // The sensitivity raises every raise month by one point.
        Assert.True((await _revs.SensitivityAsync(_kaya, _pid, 0)).SalaryRaisePlus1 > 0);

        var ex = await Assert.ThrowsAsync<RevException>(() => _revs.SaveAssumptionsAsync(_kaya, _pid, 0, Req(r.Version, [0, 0, -1m, 0, 0, 0, 0, 0, 0, 0, 0, 0])));
        Assert.Equal("Mart: maaş artışı %0 ile %100 arasında olmalı.", ex.Message);
    }

    [Fact]
    public async Task The_projects_units_come_with_the_rev_and_a_unit_added_in_the_cost_joins_the_project()
    {
        var r = await _revs.GetAsync(_kaya, _pid, 0);
        Assert.Equal([1], r.ProjectUnitIds); // chosen when the project was opened

        // Staff of another unit on Maliyet hesabı: that unit becomes one of the project's units.
        await _revs.SaveCostAsync(_kaya, _pid, 0, new SaveCostRequest(r.Version, [Line(2) with { UnitId = 2 }], []));
        Assert.Equal([1, 2], (await _revs.GetAsync(_kaya, _pid, 0)).ProjectUnitIds.Order());
        Assert.Equal(2, (await _projects.GetAsync(_kaya, _pid)).Units.Count);

        // Saving again adds nothing twice.
        r = await _revs.GetAsync(_kaya, _pid, 0);
        await _revs.SaveCostAsync(_kaya, _pid, 0, new SaveCostRequest(r.Version, [.. r.Personnel], []));
        Assert.Equal(2, _db.Set<ProjectUnit>().Count(u => u.ProjectId == _pid));
    }

    [Fact]
    public async Task Too_long_input_gets_a_message_instead_of_an_error_page()
    {
        await _revs.UploadAsync(_kaya, _pid, 0, DocumentKind.BackingFile, new string('a', 300) + ".pdf", new string('x', 200), [1, 2, 3]);
        var doc = _db.Documents.AsNoTracking().Single();
        Assert.Equal(260, doc.FileName.Length);
        Assert.EndsWith(".pdf", doc.FileName);
        Assert.Equal("application/octet-stream", doc.ContentType);

        var ex = await Assert.ThrowsAsync<RevException>(() => _revs.AddIssueAsync(_kaya, _pid, 0, "Konu", "Madde 12.3.4 ek protokol"));
        Assert.Equal("Madde numarası en fazla 20 karakter olabilir.", ex.Message);
    }
}
