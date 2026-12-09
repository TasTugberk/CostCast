using System.Text;
using CostCast.Domain.Model;
using CostCast.Infrastructure.Audit;
using CostCast.Infrastructure.AzureDevOps;
using CostCast.Infrastructure.Data;
using CostCast.Infrastructure.Projects;
using CostCast.Infrastructure.Reports;
using CostCast.Infrastructure.Revs;
using CostCast.Infrastructure.Tests.Revs;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace CostCast.Infrastructure.Tests.Reports;

public class AuditReportTests
{
    private static readonly byte[] Docx = [(byte)'P', (byte)'K', 3, 4, 1, 2, 3];
    private readonly CostCastDbContext _db;
    private readonly FixedClock _clock = new(new DateTimeOffset(2026, 12, 3, 9, 0, 0, TimeSpan.Zero));
    private readonly ProjectService _projects;
    private readonly RevService _revs;
    private readonly Actor _kaya, _arslan, _lead;
    private readonly int _p1, _p2;

    public AuditReportTests()
    {
        _db = new(new DbContextOptionsBuilder<CostCastDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        _db.Database.EnsureCreated();
        _projects = new ProjectService(_db, new RevCalculator(_db), _clock);
        _revs = new RevService(_db, new FakeAzureDevOpsClient(Options.Create(new AzureDevOpsOptions())), _clock);
        User U(string a, string n, UserRoles r) { var u = new User { Account = a, DisplayName = n, Roles = r }; _db.Users.Add(u); _db.SaveChanges(); return u; }
        var kaya = U("kurum\\ekaya", "E. Kaya", UserRoles.ProjectManager);
        var arslan = U("kurum\\sarslan", "S. Arslan", UserRoles.ProjectManager);
        var lead = U("kurum\\ademir", "A. Demir", UserRoles.TeamLead);
        (_kaya, _arslan, _lead) = (new(kaya.Id, kaya.Roles), new(arslan.Id, arslan.Roles), new(lead.Id, lead.Roles));
        _p1 = Create(_kaya, "Akıllı Sensör");
        _p2 = Create(_arslan, "Saha İzleme");
    }

    private int Create(Actor pm, string name) => _projects.CreateAsync(pm, new NewProject(name, "Müşteri", new DateOnly(2027, 1, 1), 24,
        [pm.Id], [1], RevKind.Contract, null, null)).Result;

    private async Task Send(Actor pm, int pid, int n, int people, DateOnly on)
    {
        var r = await _revs.GetAsync(pm, pid, n);
        await _revs.SaveCostAsync(pm, pid, n, new SaveCostRequest(r.Version, [new(null, 1, 2, people, 0, 12, 100, null)], []));
        await _revs.UploadAsync(pm, pid, n, DocumentKind.ClientContract, "a.docx", "x", Docx);
        await _revs.UploadAsync(pm, pid, n, DocumentKind.OurContract, "b.docx", "x", Docx);
        await _revs.GenerateOfferLetterAsync(pm, pid, n);
        await _revs.SendAsync(pm, pid, n, on);
    }

    private AuditService Audit() => new(_db, _clock);
    private ReportService Reports() => new(_db, new RevCalculator(_db), _clock);

    [Fact]
    public async Task A_pm_sees_the_log_of_their_projects_and_a_lead_sees_everything()
    {
        await _projects.CloseAsync(_kaya, _p1, ProjectStatus.Lost, "Fiyat yüksek bulundu", null);

        var mine = await Audit().ListAsync(_kaya, new AuditQuery(null, null, null, null, null, null));
        Assert.All(mine.Items, i => Assert.Equal(_p1, i.ProjectId));
        Assert.False(mine.SeesAll);
        // A project created in the same action is linked to it (this was missing before).
        var created = mine.Items.Single(i => i.Action == "project.create");
        Assert.Equal(("Proje oluşturuldu", "Akıllı Sensör"), (created.ActionLabel, created.ProjectName));
        var closed = mine.Items.Single(i => i.Action == "project.close");
        Assert.Equal("Kaybedildi · Fiyat yüksek bulundu", closed.Details); // codes in Turkish
        Assert.Equal("E. Kaya", closed.User);

        var all = await Audit().ListAsync(_lead, new AuditQuery(null, null, null, null, null, null));
        Assert.True(all.SeesAll);
        Assert.Equal([_p1, _p2], all.Projects.Select(p => p.Id).Order());
        Assert.Contains(all.Items, i => i.ProjectId == _p2);
    }

    [Fact]
    public async Task Filters_paging_and_csv()
    {
        await Send(_kaya, _p1, 0, 2, new DateOnly(2026, 11, 20));
        var q = new AuditQuery(null, null, _kaya.Id, _p1, "files", null);
        var files = await Audit().ListAsync(_lead, q);
        Assert.Equal(["Dosya yüklendi", "Dosya yüklendi", "Teklif belgesi oluşturuldu"], files.Items.Select(i => i.ActionLabel).Order());
        Assert.Contains(files.Items, i => i.Details.StartsWith("Müşterinin sözleşmesi · a.docx"));
        Assert.Single((await Audit().ListAsync(_lead, new AuditQuery(null, null, null, null, null, "B.DOCX"))).Items);
        Assert.Empty((await Audit().ListAsync(_lead, new AuditQuery(new DateOnly(2027, 1, 1), null, null, null, null, null))).Items);

        for (var i = 0; i < 60; i++) _db.AuditEntries.Add(new AuditEntry { At = _clock.GetUtcNow(), UserId = _lead.Id, Action = "unit.add", Entity = "Catalog", Details = "=HYPERLINK(\"x\")" });
        await _db.SaveChangesAsync();
        var page2 = await Audit().ListAsync(_lead, new AuditQuery(null, null, null, null, null, null, Page: 2));
        Assert.Equal(AuditService.PageSize, page2.PageSize);
        Assert.Equal(2, page2.Page);
        Assert.True(page2.Total > 60);

        var csv = await Audit().CsvAsync(_lead, new AuditQuery(null, null, null, null, "catalog", null));
        Assert.Equal(Encoding.UTF8.GetPreamble(), csv[..3]);
        var text = Encoding.UTF8.GetString(csv[3..]);
        Assert.StartsWith("Zaman;Kişi;İşlem;Proje;Rev;Ayrıntı", text);
        Assert.Contains("\"'=HYPERLINK(\"\"x\"\")\"", text); // formula neutralised and quoted
    }

    [Fact]
    public async Task Report_counts_offers_outcomes_and_negotiation_change()
    {
        // P1: Rev.0 sent in November, Rev.1 (smaller team) sent in December, won.
        await Send(_kaya, _p1, 0, 3, new DateOnly(2026, 11, 20));
        await _revs.OpenNextAsync(_kaya, _p1, new NewRevRequest(RevKind.PriceOnly, "İndirim istendi", 0, true, null));
        await Send(_kaya, _p1, 1, 2, new DateOnly(2026, 12, 1));
        await _projects.CloseAsync(_kaya, _p1, ProjectStatus.Won, null, null);
        // P2: Rev.0 sent, lost.
        await Send(_arslan, _p2, 0, 1, new DateOnly(2026, 11, 25));
        await _projects.CloseAsync(_arslan, _p2, ProjectStatus.Lost, "Fiyat yüksek bulundu", null);

        var offer = (int pid, int n) => Math.Round(_revs.GetAsync(_lead, pid, n).Result.Cost.Offer, MidpointRounding.AwayFromZero);
        var r = await Reports().GetAsync(_lead, new DateOnly(2026, 11, 1), new DateOnly(2026, 12, 31));

        Assert.Equal(3, r.Kpis.SentCount);
        Assert.Equal(offer(_p1, 0) + offer(_p1, 1) + offer(_p2, 0), r.Kpis.SentValue);
        Assert.Equal((1, offer(_p1, 1)), (r.Kpis.WonCount, r.Kpis.WonValue)); // value = last sent offer
        Assert.Equal((1, offer(_p2, 0)), (r.Kpis.LostCount, r.Kpis.LostValue));
        Assert.Equal(50m, r.Kpis.WinRate);
        Assert.Equal(2m, r.Kpis.AvgRounds);
        Assert.Equal(Math.Round((offer(_p1, 1) - offer(_p1, 0)) / offer(_p1, 0) * 100, 1), r.Kpis.AvgChangePercent);
        Assert.True(r.Kpis.AvgChangePercent < 0);

        Assert.Equal(["2026-11", "2026-12"], r.Months.Select(m => m.Month));
        Assert.Equal((2, 0, 0), (r.Months[0].SentCount, r.Months[0].WonCount, r.Months[0].LostCount));
        Assert.Equal((1, 1, 1), (r.Months[1].SentCount, r.Months[1].WonCount, r.Months[1].LostCount));
        Assert.Equal("Fiyat yüksek bulundu", Assert.Single(r.Reasons).Reason);
        Assert.Equal(2, r.Pms.Count);
        Assert.Equal(["Kabul edildi", "Kaybedildi"], r.Projects.Select(p => p.Status).Order());

        // A PM only sees their own projects; outside the period nothing is counted.
        var mine = await Reports().GetAsync(_arslan, new DateOnly(2026, 11, 1), new DateOnly(2026, 12, 31));
        Assert.Equal((1, 0, 1), (mine.Kpis.SentCount, mine.Kpis.WonCount, mine.Kpis.LostCount));
        Assert.Empty(mine.Pms);
        Assert.Equal(0, (await Reports().GetAsync(_lead, new DateOnly(2025, 1, 1), new DateOnly(2025, 12, 31))).Kpis.SentCount);
        await Assert.ThrowsAsync<ReportException>(() => Reports().GetAsync(_lead, new DateOnly(2026, 12, 1), new DateOnly(2026, 1, 1)));

        var csv = Encoding.UTF8.GetString((await Reports().ProjectsCsvAsync(_lead, new DateOnly(2026, 11, 1), new DateOnly(2026, 12, 31)))[3..]);
        Assert.StartsWith("Proje;Müşteri;Proje yöneticileri;Durum", csv);
        Assert.Contains("Saha İzleme;Müşteri;S. Arslan;Kaybedildi", csv);

        // The CSV keeps only the rows the table's filters keep (name in any case, status, PM).
        async Task<string[]> Rows(ReportService.ProjectFilter f) =>
            Encoding.UTF8.GetString((await Reports().ProjectsCsvAsync(_lead, new DateOnly(2026, 11, 1), new DateOnly(2026, 12, 31), default, f))[3..])
                .Split('\n', StringSplitOptions.RemoveEmptyEntries).Skip(1).ToArray();
        var all = await Rows(new());
        Assert.True(all.Length > 1);
        Assert.Equal(["Saha İzleme"], (await Rows(new("SAHA İZ"))).Select(r => r.Split(';')[0]));
        Assert.All(await Rows(new(Status: "Kaybedildi")), r => Assert.Contains(";Kaybedildi;", r));
        Assert.All(await Rows(new(Pm: "S. Arslan")), r => Assert.Contains("S. Arslan", r));
        Assert.Empty(await Rows(new(Pm: "Arslan"))); // a whole name, not a part of one
    }

    [Fact]
    public async Task Log_lines_read_in_turkish_dates_and_category_names()
    {
        _db.AuditEntries.Add(new AuditEntry { At = _clock.GetUtcNow(), UserId = _lead.Id, Action = "category.add", Entity = "Catalog", Details = "Eğitim" });
        _db.AuditEntries.Add(new AuditEntry { At = _clock.GetUtcNow(), UserId = _lead.Id, Action = "rev.info", Entity = "Rev", ProjectId = _p1, RevNumber = 0, Details = "Rev.0 · son yanıt 2026-12-22" });
        await _db.SaveChangesAsync();
        var items = (await Audit().ListAsync(_lead, new AuditQuery(null, null, null, null, null, null))).Items;
        Assert.Equal(("Gider kategorisi eklendi", "categories"), (items.Single(i => i.Action == "category.add").ActionLabel, items.Single(i => i.Action == "category.add").Category));
        Assert.Equal("Rev.0 · son yanıt 22 Ara 2026", items.Single(i => i.Action == "rev.info").Details);
        Assert.Single((await Audit().ListAsync(_lead, new AuditQuery(null, null, null, null, "categories", null))).Items);
    }
}
