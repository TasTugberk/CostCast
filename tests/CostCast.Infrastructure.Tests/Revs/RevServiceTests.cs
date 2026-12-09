using CostCast.Domain.Costing;
using CostCast.Domain.Model;
using CostCast.Infrastructure.AzureDevOps;
using CostCast.Infrastructure.Data;
using CostCast.Infrastructure.Projects;
using CostCast.Infrastructure.Revs;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace CostCast.Infrastructure.Tests.Revs;

internal sealed class FixedClock(DateTimeOffset now) : TimeProvider
{
    public override DateTimeOffset GetUtcNow() => now;
    public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.CreateCustomTimeZone("TR", TimeSpan.FromHours(3), "TR", "TR");
}

public class RevServiceTests
{
    private readonly CostCastDbContext _db;
    private readonly RevService _revs;
    private readonly ProjectService _projects;
    private readonly IAzureDevOpsClient _azure = new FakeAzureDevOpsClient(Options.Create(new AzureDevOpsOptions()));
    private readonly Actor _kaya;
    private readonly int _pid;
    private static long R(decimal v) => (long)Math.Round(v, MidpointRounding.AwayFromZero);
    private static readonly byte[] Docx = [(byte)'P', (byte)'K', 3, 4, 1, 2, 3];

    public RevServiceTests()
    {
        _db = new(new DbContextOptionsBuilder<CostCastDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        _db.Database.EnsureCreated();
        // The design's numbers in USD: the installation table counts as a USD table here (TL tables: TlTableTests).
        _db.TitleCostTables.Single().Currency = Currencies.Usd;
        _db.SaveChanges();
        var clock = new FixedClock(new DateTimeOffset(2026, 12, 3, 9, 0, 0, TimeSpan.Zero));
        _revs = new RevService(_db, _azure, clock);
        _projects = new ProjectService(_db, new RevCalculator(_db), clock);
        var u = new User { Account = "kurum\\ekaya", DisplayName = "E. Kaya", Roles = UserRoles.ProjectManager };
        _db.Users.Add(u);
        _db.SaveChanges();
        _kaya = new Actor(u.Id, UserRoles.ProjectManager);
        _pid = _projects.CreateAsync(_kaya, new NewProject("Akıllı Sensör Platformu", "Örnek Müşteri A.Ş.", new DateOnly(2027, 1, 1), 24,
            [u.Id], [1, 2, 4], RevKind.Contract, new DateOnly(2026, 12, 12), "SENSOR-PLATFORM")).Result;
    }

    // The design's Rev.3: Yazılım (unit 1), Elektronik (2), Test (4); titles 1..5 = Araştırmacı … Kıdemli Başuzman.
    private static SaveCostRequest DesignRev3(uint version) => new(version,
    [
        new(null, 1, 3, 1, 0, 24, 100, null), new(null, 1, 2, 2, 0, 24, 100, null), new(null, 1, 1, 2, 3, 18, 100, null),
        new(null, 2, 4, 1, 0, 24, 50, null), new(null, 2, 2, 1, 0, 18, 100, null),
        new(null, 4, 2, 1, 12, 12, 100, null), new(null, 4, 1, 1, 12, 12, 50, null), new(null, 4, 2, 1, 20, 4, 100, null)
    ],
    [
        // Categories: 2 Demirbaş, 6 Sarf malzemesi, 1 Seyahat, 5 Hizmet alımı (a description only where it adds something).
        new(null, "Makine ve teçhizat", null, 1_850_000, 3, null, 2), new(null, "", null, 640_000, 9, null, 6),
        new(null, "", null, 220_000, 21, null, 1), new(null, "", null, 900_000, 15, null, 5)
    ]);

    private async Task<RevDetail> Rev0() => await _revs.GetAsync(_kaya, _pid, 0);

    [Fact]
    public async Task Saved_cost_matches_the_design_numbers()
    {
        var r = await Rev0();
        Assert.Equal(new DateOnly(2026, 12, 1), r.Assumptions.PriceDate);
        await _revs.SaveCostAsync(_kaya, _pid, 0, DesignRev3(r.Version));

        var after = await Rev0();
        Assert.Equal(36_879_866, R(after.Cost.Offer));
        Assert.Equal(160m, after.Cost.PersonMonths);
        Assert.Equal(8, after.Personnel.Count);
        Assert.Equal(16_707_198, R(after.Cost.Units.Single(u => u.Unit == "Yazılım Geliştirme").Cost));
    }

    [Fact]
    public async Task Newer_title_costs_need_a_decision_before_sending()
    {
        await _revs.SaveCostAsync(_kaya, _pid, 0, DesignRev3((await Rev0()).Version));
        _db.TitleCostTables.Add(new Domain.Model.TitleCostTable
        {
            EffectiveFrom = new DateOnly(2027, 1, 1), SavedAt = DateTimeOffset.UtcNow,
            Entries = [.. new[] { (1, 95_000m), (2, 118_000m), (3, 142_000m), (4, 168_000m), (5, 196_000m) }
                .Select(x => new TitleCostEntry { TitleId = x.Item1, MonthlyCost = x.Item2 * 1.15m })]
        });
        await _db.SaveChangesAsync();

        var r = await Rev0();
        Assert.NotNull(r.TitleCostUpdate);
        Assert.Null(r.TitleCostUpdate!.Decided);
        Assert.Equal(37_722_355, R(r.TitleCostUpdate.OfferWithNew));
        Assert.False(r.Checklist.Single(s => s.Key == "title-costs").Done);

        await _revs.DecideTitleCostsAsync(_kaya, _pid, 0, useNew: true);
        r = await Rev0();
        Assert.Equal(37_722_355, R(r.Cost.Offer));
        Assert.True(r.Checklist.Single(s => s.Key == "title-costs").Done);
    }

    [Theory]
    [InlineData("Rev.0: 20 ay · Yazılım 5 → 4 kişi · 900.000 $ → 850.000 $", "20 ay · Yazılım 5 → 4 kişi")]
    [InlineData("Rev.1: Rev.1 ile aynı · 37.722.355 ₺ → 34.342.617 ₺", "Teklif 37.722.355 ₺ → 34.342.617 ₺")] // written before the fix
    [InlineData("bozuk", null)]
    public void An_old_scenario_is_named_from_the_change_log(string details, string? name) =>
        Assert.Equal(name, RevService.NameFromLog(details));

    [Fact]
    public async Task A_new_table_shows_its_effect_on_draft_revs_before_it_is_saved()
    {
        await _revs.SaveCostAsync(_kaya, _pid, 0, DesignRev3((await Rev0()).Version));
        var entries = new[] { (1, 95_000m), (2, 118_000m), (3, 142_000m), (4, 168_000m), (5, 196_000m) }
            .Select(x => new CostCast.Infrastructure.Catalog.TitleCostEntryRow(x.Item1, x.Item2 * 1.15m)).ToList();

        var impact = Assert.Single(await _revs.TitleCostImpactAsync(new DateOnly(2027, 1, 1), entries));
        // The same numbers as moving the Rev to that table once it is saved (Newer_title_costs_need_a_decision_before_sending).
        Assert.Equal((_pid, 0, 36_879_866m, 37_722_355m), (impact.ProjectId, impact.RevNumber, impact.OfferNow, impact.OfferWithNew));
        Assert.Single(_db.TitleCostTables); // nothing saved
        // A date not after the latest table has no effect to show (saving it is refused).
        Assert.Empty(await _revs.TitleCostImpactAsync(_db.TitleCostTables.Single().EffectiveFrom, entries));
    }

    [Fact]
    public async Task Compare_follows_lines_through_the_revs_in_between_and_adds_up()
    {
        // Rev.0: the design's lines. Rev.1: saha testi removed, Elektronik Uzman 18 → 20 months. Rev.2: a new other cost.
        await MakeReadyToSend();
        await _revs.SendAsync(_kaya, _pid, 0, new DateOnly(2026, 12, 3));
        await _revs.OpenNextAsync(_kaya, _pid, new NewRevRequest(RevKind.PriceOnly, "Müşteri saha testini istemiyor", 0, true, null));
        var r1 = await _revs.GetAsync(_kaya, _pid, 1);
        var p1 = r1.Personnel.Take(7).ToList();
        p1[4] = p1[4] with { Months = 20 };
        await _revs.SaveCostAsync(_kaya, _pid, 1, new SaveCostRequest(r1.Version, p1, r1.Others));
        await MakeReadyToSend(1);
        await _revs.SendAsync(_kaya, _pid, 1, new DateOnly(2026, 12, 10));
        await _revs.OpenNextAsync(_kaya, _pid, new NewRevRequest(RevKind.Contract, null, 1, true, null));
        await _revs.AddContractChangeAsync(_kaya, _pid, 2, new NewContractChange("17.2", "Gecikme cezası", "binde iki", "binde bir", null));
        var r2 = await _revs.GetAsync(_kaya, _pid, 2);
        await _revs.SaveCostAsync(_kaya, _pid, 2, new SaveCostRequest(r2.Version, r2.Personnel,
            [.. r2.Others, new OtherCostLineDto(null, "", null, 300_000, 2, null, 4)])); // Yazılım lisansı

        var c = await _revs.CompareAsync(_kaya, _pid, 0, 2);

        var offer0 = R((await Rev0()).Cost.Offer);
        var offer2 = R((await _revs.GetAsync(_kaya, _pid, 2)).Cost.Offer);
        Assert.Equal(offer0, c.A.Offer);
        Assert.Equal(offer2, c.B.Offer);
        Assert.Equal(offer2 - offer0, c.Difference);
        Assert.Equal(c.Difference, c.Items.Sum(i => i.Impact));

        var lines = c.Items.Where(i => i.Kind is CompareItemKind.Personnel or CompareItemKind.Other).ToList();
        Assert.Equal(3, lines.Count); // the 6 other personnel lines and 4 other costs are matched through Rev.1, not "removed + added"
        var months = lines.Single(i => i.Change == LineChange.Changed);
        Assert.Equal("Elektronik Tasarım · Uzman Araştırmacı", months.Name);
        Assert.Equal("1 kişi · Oca 27 – Haz 28 (18 ay) · %100", months.Before);
        Assert.Equal("1 kişi · Oca 27 – Ağu 28 (20 ay) · %100", months.After);
        Assert.True(months.Impact > 0);
        var removed = lines.Single(i => i.Change == LineChange.Removed);
        Assert.Equal("—", removed.After);
        Assert.True(removed.Impact < 0);
        var added = lines.Single(i => i.Change == LineChange.Added);
        Assert.Equal("Yazılım lisansı", added.Name);
        Assert.Equal("300.000 $ · Mar 27", added.After);
        Assert.All(c.Items.Where(i => i.Kind is CompareItemKind.Schedule or CompareItemKind.Rates or CompareItemKind.Shares),
            i => Assert.Equal(LineChange.Unchanged, i.Change));

        Assert.Equal([1, 2], c.Rounds.Select(r => r.Number));
        Assert.Equal("Müşteri saha testini istemiyor", c.Rounds[0].Reason);
        var article = Assert.Single(c.Articles);
        Assert.Equal((2, "17.2"), (article.RevNumber, article.ArticleNo));

        // Defaults: the latest Rev against the one before it.
        var latest = await _revs.CompareAsync(_kaya, _pid, null, null);
        Assert.Equal((1, 2), (latest.A.Number, latest.B.Number));
        Assert.Equal(400, (await Assert.ThrowsAsync<RevException>(() => _revs.CompareAsync(_kaya, _pid, 2, 1))).Status);
        Assert.Equal(404, (await Assert.ThrowsAsync<RevException>(() => _revs.CompareAsync(_kaya, _pid, 0, 7))).Status);
        Assert.Equal(404, (await Assert.ThrowsAsync<RevException>(() => _revs.CompareAsync(new Actor(999, UserRoles.ProjectManager), _pid, 0, 2))).Status);
    }

    private static ScenarioChanges Changes(int? duration = null, Dictionary<int, int>? people = null, Dictionary<int, decimal>? prices = null) =>
        new(duration, people ?? [], prices ?? []);

    [Fact]
    public async Task Scenarios_preview_save_survive_cost_saves_and_apply_to_a_draft()
    {
        await _revs.SaveCostAsync(_kaya, _pid, 0, DesignRev3((await Rev0()).Version));
        var neg = await _revs.GetNegotiationAsync(_kaya, _pid, 0);
        Assert.Equal(36_879_866, R(neg.Offer));
        Assert.True(neg.Editable);
        var yazilimArastirmaci = neg.Lines[2].Id;     // Yazılım · Araştırmacı, 2 people
        var hizmet = neg.Others.Single(o => o.Name == "Hizmet alımı").Id;

        var ch = Changes(20, new() { [yazilimArastirmaci] = 1 }, new() { [hizmet] = 600_000m });
        var preview = await _revs.PreviewScenarioAsync(_kaya, _pid, 0, ch);
        Assert.Equal("20 ay · Yazılım 5 → 4 kişi · hizmet alımı 600 bin", preview.Name);
        Assert.True(preview.Offer < neg.Offer);
        Assert.Equal(4, preview.Units.Single(u => u.Unit == "Yazılım Geliştirme").People);
        Assert.Equal(5, preview.Units.Single(u => u.Unit == "Yazılım Geliştirme").BasePeople);
        Assert.Equal(R(preview.Personnel + preview.Other + preview.KurumPayi + preview.Tolerance), R(preview.Offer));

        await Assert.ThrowsAsync<RevException>(() => _revs.SaveScenarioAsync(_kaya, _pid, 0, new SaveScenarioRequest("aynı", Changes(24))));
        var sid = await _revs.SaveScenarioAsync(_kaya, _pid, 0, new SaveScenarioRequest("Müşteri 10 Ara toplantısında sordu",
            Changes(20, new() { [yazilimArastirmaci] = 1, [neg.Lines[0].Id] = 1 }, new() { [hizmet] = 600_000m })));

        // Saving the cost again keeps line ids, so the scenario still points at the right lines.
        var rev = await Rev0();
        await _revs.SaveCostAsync(_kaya, _pid, 0, new SaveCostRequest(rev.Version, rev.Personnel, rev.Others));
        Assert.Equal(rev.Personnel.Select(p => p.Id), (await Rev0()).Personnel.Select(p => p.Id));

        neg = await _revs.GetNegotiationAsync(_kaya, _pid, 0);
        var saved = Assert.Single(neg.Scenarios);
        Assert.Equal(sid, saved.Id);
        Assert.Equal(0, saved.StaleLines);
        Assert.Equal(R(preview.Offer), R(saved.Offer));
        Assert.Equal([yazilimArastirmaci], saved.Changes.People.Keys); // unchanged head counts are not stored
        Assert.Equal("E. Kaya", saved.CreatedBy);

        await _revs.SetTargetAsync(_kaya, _pid, 0, 34_000_000.4m);
        Assert.Equal(34_000_000m, (await _revs.GetNegotiationAsync(_kaya, _pid, 0)).TargetOffer);
        await Assert.ThrowsAsync<RevException>(() => _revs.SetTargetAsync(_kaya, _pid, 0, -1));
        // A target at or above the offer is a typing mistake ("187.000" + "187000"), not a request for a discount.
        var tooBig = await Assert.ThrowsAsync<RevException>(() => _revs.SetTargetAsync(_kaya, _pid, 0, 187_000_187_000m));
        Assert.Equal("Hedef, Rev.0 teklifinden (36.879.866 $) küçük olmalı.", tooBig.Message);
        Assert.Equal(34_000_000m, (await _revs.GetNegotiationAsync(_kaya, _pid, 0)).TargetOffer);
        await Assert.ThrowsAsync<RevException>(() => _revs.PreviewScenarioAsync(_kaya, _pid, 0, Changes(0)));

        neg = await _revs.GetNegotiationAsync(_kaya, _pid, 0);
        await _revs.ApplyScenarioAsync(_kaya, _pid, 0, new ApplyScenarioRequest(neg.Version, saved.Changes));
        var applied = await Rev0();
        Assert.Equal(R(preview.Offer), R(applied.Cost.Offer));
        Assert.Equal(20, applied.Assumptions.DurationMonths);
        Assert.Equal(1, applied.Personnel.Single(p => p.Id == yazilimArastirmaci).People);
        Assert.Equal(600_000m, applied.Others.Single(o => o.Id == hizmet).Price);
        // The change log says what the scenario changed (it once said "Rev.0 ile aynı", described after applying).
        Assert.StartsWith("Rev.0: 20 ay · Yazılım 5 → 4 kişi · hizmet alımı 600 bin · 36.879.866 $ → ", _db.AuditEntries.Single(a => a.Action == "rev.scenario").Details);
        // The applied scenario keeps the name it was saved with instead of "Rev.0 ile aynı", and says it was applied.
        var listed = Assert.Single((await _revs.GetNegotiationAsync(_kaya, _pid, 0)).Scenarios);
        Assert.True(listed.Applied);
        Assert.Equal(preview.Name, listed.Name);

        // A scenario applied before names were kept gets its name and "applied" from the change log, once.
        var row = _db.Set<Scenario>().Single(s => s.Id == sid);
        (row.Name, row.AppliedAt) = (null, null);
        await _db.SaveChangesAsync();
        _db.ChangeTracker.Clear();
        listed = Assert.Single((await _revs.GetNegotiationAsync(_kaya, _pid, 0)).Scenarios);
        Assert.True(listed.Applied);
        Assert.Equal(preview.Name, listed.Name);
        Assert.Equal(_db.AuditEntries.Single(a => a.Action == "rev.scenario").At, _db.Set<Scenario>().AsNoTracking().Single(s => s.Id == sid).AppliedAt);

        await _revs.DeleteScenarioAsync(_kaya, _pid, 0, sid);
        Assert.Empty((await _revs.GetNegotiationAsync(_kaya, _pid, 0)).Scenarios);
    }

    [Fact]
    public async Task A_scenario_can_change_a_work_ratio()
    {
        await _revs.SaveCostAsync(_kaya, _pid, 0, DesignRev3((await Rev0()).Version));
        var neg = await _revs.GetNegotiationAsync(_kaya, _pid, 0);
        var line = neg.Lines.First(l => l.WorkRatioPercent == 100);
        var ch = new ScenarioChanges(null, new Dictionary<int, int>(), new Dictionary<int, decimal>(), new Dictionary<int, decimal> { [line.Id] = 50 });

        var preview = await _revs.PreviewScenarioAsync(_kaya, _pid, 0, ch);
        Assert.True(preview.Offer < neg.Offer);
        Assert.True(preview.PersonMonths < neg.PersonMonths);
        Assert.Contains($"{line.Title} %100 → %50", preview.Name);

        await _revs.ApplyScenarioAsync(_kaya, _pid, 0, new ApplyScenarioRequest(neg.Version, ch));
        var rev = await Rev0();
        Assert.Equal(50m, rev.Personnel.Single(p => p.Id == line.Id).WorkRatioPercent);
        Assert.Equal(R(preview.Offer), R(rev.Cost.Offer));
    }

    [Fact]
    public async Task A_sent_rev_keeps_its_cost_and_the_next_rev_can_start_from_a_scenario()
    {
        await MakeReadyToSend();
        await _revs.SendAsync(_kaya, _pid, 0, new DateOnly(2026, 12, 3));
        var neg = await _revs.GetNegotiationAsync(_kaya, _pid, 0);
        Assert.False(neg.Editable);
        Assert.True(neg.CanOpenNext);

        var saha = neg.Lines[7].Id;
        var sid = await _revs.SaveScenarioAsync(_kaya, _pid, 0, new SaveScenarioRequest("Madde 9.3 kabul edilmezse", Changes(people: new() { [saha] = 0 })));
        var offer = (await _revs.GetNegotiationAsync(_kaya, _pid, 0)).Scenarios.Single().Offer;
        Assert.Equal(409, (await Assert.ThrowsAsync<RevException>(() =>
            _revs.ApplyScenarioAsync(_kaya, _pid, 0, new ApplyScenarioRequest(neg.Version, Changes(people: new() { [saha] = 0 }))))).Status);

        await _revs.OpenNextAsync(_kaya, _pid, new NewRevRequest(RevKind.PriceOnly, "Saha testi istenmiyor", 0, true, null, sid));
        var rev1 = await _revs.GetAsync(_kaya, _pid, 1);
        Assert.Equal(7, rev1.Personnel.Count);
        Assert.Equal(R(offer), R(rev1.Cost.Offer));
        Assert.Contains(rev1.Notes, n => n.Text.StartsWith("Rev.0 pazarlık senaryosuyla açıldı: Test 3 → 2 kişi"));
        Assert.Equal(36_879_866, R((await Rev0()).Cost.Offer)); // the sent Rev did not change
    }

    [Fact]
    public async Task Sensitivity_matches_the_design_numbers()
    {
        await _revs.SaveCostAsync(_kaya, _pid, 0, DesignRev3((await Rev0()).Version));
        var s = await _revs.SensitivityAsync(_kaya, _pid, 0);

        Assert.True(s.SalaryRaisePlus1 > 0);
        Assert.True(s.PriceIncreasePlus5 > 0);
        Assert.Equal(6, s.LaterStart.Count);
        Assert.Equal("2027-04", s.LaterStart[2].Month);
        Assert.Equal(2_263_328m, s.LaterStart[2].Difference); // golden number: April instead of January
        Assert.True(s.LaterStart.Zip(s.LaterStart.Skip(1)).All(p => p.Second.Difference >= p.First.Difference));
    }

    [Fact]
    public async Task Uploading_the_clients_contract_fills_the_changed_articles()
    {
        var ours = Documents.ContractComparisonTests.Docx("MADDE 1 – KONU", "Sensör platformu.", "MADDE 9 – KABUL", "Fabrika kabul testi.", "MADDE 17 – CEZA", "Binde bir ceza.");
        var theirs = Documents.ContractComparisonTests.Docx("MADDE 1 – KONU", "Sensör platformu.", "MADDE 9 – KABUL", "Fabrika ve saha kabul testi.", "MADDE 14 – YERLİ", "%60 yerli.", "MADDE 17 – CEZA", "Binde bir ceza.");
        await MakeReadyToSend();
        await _revs.UploadAsync(_kaya, _pid, 0, DocumentKind.OurContract, "Sozlesme_yanit.docx", "application/octet-stream", ours);
        await _revs.SendAsync(_kaya, _pid, 0, new DateOnly(2026, 12, 3));
        await _revs.OpenNextAsync(_kaya, _pid, new NewRevRequest(RevKind.Contract, null, 0, true, null));
        var manual = await _revs.AddContractChangeAsync(_kaya, _pid, 1, new NewContractChange("Ek-2", "Teslim planı", "Yeni plan", null, null));

        await _revs.UploadAsync(_kaya, _pid, 1, DocumentKind.ClientContract, "Sozlesme_musteri_v2.docx", "application/octet-stream", theirs);
        var rev1 = await _revs.GetAsync(_kaya, _pid, 1);
        Assert.Equal("Rev.0'daki bizim sözleşmemizle karşılaştırıldı: 1 değişti, 1 yeni.", rev1.Documents.Single(d => d.Kind == DocumentKind.ClientContract && !d.Replaced).ComparisonNote);
        Assert.Equal(["Ek-2", "9", "14"], rev1.ContractChanges.Select(c => c.ArticleNo).OrderBy(x => x == "Ek-2" ? "" : x.PadLeft(3)));
        var nine = rev1.ContractChanges.Single(c => c.ArticleNo == "9");
        Assert.Equal((ContractChangeKind.Changed, "Fabrika kabul testi.", "Fabrika ve saha kabul testi."), (nine.Kind, nine.Before, nine.After));
        await _revs.SetImpactAsync(_kaya, _pid, 1, nine.Id, ChangeImpact.Cost, "Test ve Doğrulama · saha testi");

        // A corrected file: the assessment of the unchanged article 9 is kept, the hand-entered article stays.
        await _revs.UploadAsync(_kaya, _pid, 1, DocumentKind.ClientContract, "Sozlesme_musteri_v2b.docx", "application/octet-stream", theirs);
        rev1 = await _revs.GetAsync(_kaya, _pid, 1);
        Assert.Equal(ChangeImpact.Cost, rev1.ContractChanges.Single(c => c.ArticleNo == "9").Impact);
        Assert.Equal("Test ve Doğrulama · saha testi", rev1.ContractChanges.Single(c => c.ArticleNo == "9").CostLink);
        Assert.Contains(rev1.ContractChanges, c => c.Id == manual);
        Assert.Equal(3, rev1.ContractChanges.Count);

        // Our reply compared with the client's file of the same Rev (comparison page, "Bizim sözleşmemiz").
        Assert.Null((await _revs.CompareAsync(_kaya, _pid, 0, 1)).OurReply);
        var reply = Documents.ContractComparisonTests.Docx("MADDE 1 – KONU", "Sensör platformu.", "MADDE 9 – KABUL", "Fabrika ve saha kabul testi. Saha giderleri müşteriye aittir.", "MADDE 14 – YERLİ", "%60 yerli.", "MADDE 17 – CEZA", "Binde bir ceza.");
        await _revs.UploadAsync(_kaya, _pid, 1, DocumentKind.OurContract, "Sozlesme_yanit_Rev1.docx", "application/octet-stream", reply);
        var ourReply = (await _revs.CompareAsync(_kaya, _pid, 0, 1)).OurReply!;
        Assert.Equal("9", Assert.Single(ourReply.Articles).ArticleNo);

        // A file without recognisable articles: nothing is guessed.
        await _revs.UploadAsync(_kaya, _pid, 1, DocumentKind.ClientContract, "serbest.docx", "application/octet-stream", Documents.ContractComparisonTests.Docx("Serbest metin."));
        rev1 = await _revs.GetAsync(_kaya, _pid, 1);
        Assert.StartsWith("Maddeler otomatik bulunamadı", rev1.Documents.Single(d => d.Kind == DocumentKind.ClientContract && !d.Replaced).ComparisonNote);
        Assert.Equal(3, rev1.ContractChanges.Count);
    }

    [Fact]
    public async Task Compare_needs_two_revs()
    {
        var e = await Assert.ThrowsAsync<RevException>(() => _revs.CompareAsync(_kaya, _pid, null, null));
        Assert.Equal(400, e.Status);
    }

    private async Task MakeReadyToSend(int n = 0)
    {
        var r = await _revs.GetAsync(_kaya, _pid, n);
        if (r.Cost.People == 0) await _revs.SaveCostAsync(_kaya, _pid, n, DesignRev3(r.Version));
        await _revs.UploadAsync(_kaya, _pid, n, DocumentKind.ClientContract, "Sozlesme_musteri.docx", "application/octet-stream", Docx);
        await _revs.UploadAsync(_kaya, _pid, n, DocumentKind.OurContract, "Sozlesme_yanit.docx", "application/octet-stream", Docx);
        await _revs.GenerateOfferLetterAsync(_kaya, _pid, n);
    }

    [Fact]
    public async Task Sending_needs_every_step_and_freezes_the_rev()
    {
        var blocked = await Assert.ThrowsAsync<RevException>(() => _revs.SendAsync(_kaya, _pid, 0, new DateOnly(2026, 12, 3)));
        Assert.StartsWith("Önce tamamlayın:", blocked.Message);

        await MakeReadyToSend();
        Assert.All((await Rev0()).Checklist, s => Assert.True(s.Done, s.Label));
        await _revs.SendAsync(_kaya, _pid, 0, new DateOnly(2026, 12, 3));

        var sent = await Rev0();
        Assert.Equal(RevStatus.Sent, sent.Status);
        Assert.False(sent.Editable);
        var frozen = await Assert.ThrowsAsync<RevException>(() => _revs.SaveCostAsync(_kaya, _pid, 0, DesignRev3(sent.Version)));
        Assert.Equal(409, frozen.Status);
        // Notes and open issues stay open after sending.
        await _revs.AddNoteAsync(_kaya, _pid, 0, "Müşteri toplantısı: indirim istendi.", publish: false);
        await _revs.AddIssueAsync(_kaya, _pid, 0, "Saha testinin yeri netleşmeli.", "9.3");
        Assert.Single((await Rev0()).Notes);
    }

    [Fact]
    public async Task Offer_letter_becomes_stale_when_the_cost_changes()
    {
        await MakeReadyToSend();
        var r = await Rev0();
        Assert.True(r.Checklist.Single(s => s.Key == "offer-letter").Done);

        var smaller = DesignRev3(r.Version) with { Others = [] };
        await _revs.SaveCostAsync(_kaya, _pid, 0, smaller);
        var step = (await Rev0()).Checklist.Single(s => s.Key == "offer-letter");
        Assert.False(step.Done);
        Assert.Equal("Belgede eski tutar var", step.Detail);

        // Generating again makes it current; the old letter is kept as history.
        await _revs.GenerateOfferLetterAsync(_kaya, _pid, 0);
        var after = await Rev0();
        Assert.True(after.Checklist.Single(s => s.Key == "offer-letter").Done);
        Assert.Equal(2, after.Documents.Count(d => d.Kind == DocumentKind.OfferLetter));
    }

    [Fact]
    public async Task Offer_letter_needs_cost_and_a_full_payment_plan()
    {
        var noCost = await Assert.ThrowsAsync<RevException>(() => _revs.GenerateOfferLetterAsync(_kaya, _pid, 0));
        Assert.Equal("Önce maliyet hesabını girin.", noCost.Message);
        await _revs.SaveCostAsync(_kaya, _pid, 0, DesignRev3((await Rev0()).Version));
        await _revs.SavePaymentPlanAsync(_kaya, _pid, 0, [new("İmzada", 30), new("Teslimde", 60)]);
        var plan = await Assert.ThrowsAsync<RevException>(() => _revs.GenerateOfferLetterAsync(_kaya, _pid, 0));
        Assert.Equal("Ödeme planının toplamı %100 olmalı (şu an %90).", plan.Message);
        var preview = await _revs.PreviewOfferLetterAsync(_kaya, _pid, 0);
        Assert.Equal(36_879_866m, preview.Total);
    }

    [Fact]
    public async Task Unlock_with_reason_only_while_no_newer_rev_and_next_rev_copies_lines()
    {
        await MakeReadyToSend();
        await _revs.SendAsync(_kaya, _pid, 0, new DateOnly(2026, 12, 3));

        await Assert.ThrowsAsync<RevException>(() => _revs.UnlockAsync(_kaya, _pid, 0, " "));
        await _revs.UnlockAsync(_kaya, _pid, 0, "yanlış teklif belgesi işaretlendi");
        var unlocked = await Rev0();
        Assert.Equal(RevStatus.Draft, unlocked.Status);
        Assert.Contains(unlocked.Notes, n => n.Text == "Kilit açıldı: yanlış teklif belgesi işaretlendi");

        var draftBlocks = await Assert.ThrowsAsync<RevException>(() => _revs.OpenNextAsync(_kaya, _pid, new NewRevRequest(RevKind.Contract, null, 0, true, null)));
        Assert.Contains("henüz gönderilmedi", draftBlocks.Message);

        await _revs.SendAsync(_kaya, _pid, 0, new DateOnly(2026, 12, 4));
        await Assert.ThrowsAsync<RevException>(() => _revs.OpenNextAsync(_kaya, _pid, new NewRevRequest(RevKind.PriceOnly, "", 0, true, null)));
        var n = await _revs.OpenNextAsync(_kaya, _pid, new NewRevRequest(RevKind.PriceOnly, "10 Ara toplantısında %8 indirim istendi", 0, true, null));
        Assert.Equal(1, n);

        var rev1 = await _revs.GetAsync(_kaya, _pid, 1);
        Assert.Equal(RevKind.PriceOnly, rev1.Kind);
        Assert.Equal(0, rev1.CopiedFromNumber);
        Assert.Equal(8, rev1.Personnel.Count);
        Assert.All(rev1.Personnel, l => Assert.NotNull(l.CopiedFromLineId));
        Assert.Equal(R(unlocked.Cost.Offer), R(rev1.Cost.Offer));
        Assert.Equal(R(unlocked.Cost.Offer), R(rev1.Previous!.Offer));
        Assert.Equal("price", rev1.OfferLetter.Intro);

        var old = await Assert.ThrowsAsync<RevException>(() => _revs.UnlockAsync(_kaya, _pid, 0, "geri dön"));
        Assert.Contains("Daha yeni bir Rev", old.Message);
    }

    [Fact]
    public async Task Contract_changes_marking_and_manual_entry()
    {
        await MakeReadyToSend();
        await _revs.SendAsync(_kaya, _pid, 0, new DateOnly(2026, 12, 3));
        await _revs.OpenNextAsync(_kaya, _pid, new NewRevRequest(RevKind.Contract, null, 0, false, null));

        var id = await _revs.AddContractChangeAsync(_kaya, _pid, 1, new NewContractChange("17.2", "Gecikme cezası", "binde iki", "binde bir", null));
        var step = (await _revs.GetAsync(_kaya, _pid, 1)).Checklist.Single(s => s.Key == "articles");
        Assert.False(step.Done);

        await _revs.SetImpactAsync(_kaya, _pid, 1, id, ChangeImpact.Unknown, null);
        Assert.Contains("1 henüz bilinmiyor", (await _revs.GetAsync(_kaya, _pid, 1)).Checklist.Single(s => s.Key == "articles").Detail);
        await _revs.SetImpactAsync(_kaya, _pid, 1, id, ChangeImpact.No, null);
        Assert.True((await _revs.GetAsync(_kaya, _pid, 1)).Checklist.Single(s => s.Key == "articles").Done);
        // One question covers cost and time: every effect counts as evaluated.
        foreach (var effect in new[] { ChangeImpact.Time, ChangeImpact.CostAndTime, ChangeImpact.Cost })
        {
            await _revs.SetImpactAsync(_kaya, _pid, 1, id, effect, null);
            var rev = await _revs.GetAsync(_kaya, _pid, 1);
            Assert.Equal(effect, rev.ContractChanges.Single().Impact);
            Assert.True(rev.Checklist.Single(s => s.Key == "articles").Done);
        }
        await _revs.DeleteContractChangeAsync(_kaya, _pid, 1, id);
    }

    [Fact]
    public async Task Only_word_files_for_contracts_and_replaced_files_are_kept()
    {
        var bad = await Assert.ThrowsAsync<RevException>(() => _revs.UploadAsync(_kaya, _pid, 0, DocumentKind.ClientContract, "a.pdf", "application/pdf", [1, 2, 3]));
        Assert.Equal("Yalnızca Word (.docx) dosyası yüklenebilir.", bad.Message);

        await _revs.UploadAsync(_kaya, _pid, 0, DocumentKind.ClientContract, "v1.docx", "x", Docx);
        await _revs.UploadAsync(_kaya, _pid, 0, DocumentKind.ClientContract, "v2.docx", "x", Docx);
        var docs = (await Rev0()).Documents;
        Assert.Equal(2, docs.Count);
        Assert.True(docs.Single(d => d.FileName == "v1.docx").Replaced);
        Assert.Equal("v2.docx", (await Rev0()).Checklist.Single(s => s.Key == "client-file").Detail);

        var (meta, bytes) = await _revs.DownloadAsync(_kaya, _pid, 0, docs.Single(d => d.FileName == "v2.docx").Id);
        Assert.Equal(Docx, bytes);
        Assert.Equal("v2.docx", meta.FileName);
    }

    [Fact]
    public async Task Notes_marked_for_publishing_become_azure_work_items()
    {
        await _revs.AddNoteAsync(_kaya, _pid, 0, "Rev.0 değerlendirme toplantısı", publish: true);
        await _revs.AddNoteAsync(_kaya, _pid, 0, "Yalnızca CostCast'te kalsın", publish: false);

        var options = Options.Create(new AzureDevOpsOptions()); // connection off: the fake client, no tokens needed
        var tokens = new AzureTokenService(_db, new AzureDevOps.PlainProtector(), _azure, options, TimeProvider.System);
        var published = await new NotePublisher(_db, _azure, tokens, options, NullLogger<NotePublisher>.Instance).PublishPendingAsync();
        Assert.Equal(1, published);
        var notes = (await Rev0()).Notes;
        var n = notes.Single(x => x.PublishState == PublishState.Published);
        Assert.NotNull(n.AzureWorkItemId);
        Assert.Contains("/SENSOR-PLATFORM/_workitems/edit/", n.AzureUrl);
        Assert.Equal(PublishState.NotRequested, notes.Single(x => x.Text.StartsWith("Yalnızca")).PublishState);
    }

    [Fact]
    public async Task Notes_can_be_fixed_or_deleted_by_their_author_or_a_lead()
    {
        var id = await _revs.AddNoteAsync(_kaya, _pid, 0, "Müşteri %8 indirim istedi", false);
        await _revs.UpdateNoteAsync(_kaya, _pid, 0, id, "Müşteri %10 indirim istedi");
        var n = (await Rev0()).Notes.Single(x => x.Id == id);
        Assert.Equal(("Müşteri %10 indirim istedi", true), (n.Text, n.CanEdit));
        Assert.NotNull(n.EditedAt);

        // The other PM of the project may read it but not change it; a team lead may.
        var other = new User { Account = @"kurum\sarslan", DisplayName = "S. Arslan", Roles = UserRoles.ProjectManager };
        var lead = new User { Account = @"kurum\ademir", DisplayName = "A. Demir", Roles = UserRoles.TeamLead };
        _db.Users.AddRange(other, lead);
        await _db.SaveChangesAsync();
        await _projects.SetPmsAsync(_kaya, _pid, [_kaya.Id, other.Id]);
        var arslan = new Actor(other.Id, other.Roles);
        Assert.False((await _revs.GetAsync(arslan, _pid, 0)).Notes.Single(x => x.Id == id).CanEdit);
        Assert.Equal(403, (await Assert.ThrowsAsync<RevException>(() => _revs.DeleteNoteAsync(arslan, _pid, 0, id))).Status);
        await _revs.DeleteNoteAsync(new Actor(lead.Id, lead.Roles), _pid, 0, id);
        Assert.DoesNotContain((await Rev0()).Notes, x => x.Id == id);
        Assert.Equal(["rev.note-edit", "rev.note-delete"], _db.AuditEntries.Where(a => a.Action.StartsWith("rev.note")).OrderBy(a => a.Id).Select(a => a.Action));
    }

    [Fact]
    public async Task Issues_and_the_rev_info_can_be_fixed()
    {
        var iid = await _revs.AddIssueAsync(_kaya, _pid, 0, "Saha testi yeri", null);
        await _revs.UpdateIssueAsync(_kaya, _pid, iid, "Saha testinin yeri müşteriye sorulacak", "9.3");
        var i = (await Rev0()).Issues.Single();
        Assert.Equal(("Saha testinin yeri müşteriye sorulacak", "9.3"), (i.Text, i.ArticleNo));
        await _revs.DeleteIssueAsync(_kaya, _pid, iid);
        Assert.Empty((await Rev0()).Issues);

        await _revs.UpdateRevInfoAsync(_kaya, _pid, 0, null, new DateOnly(2026, 12, 20));
        Assert.Equal(new DateOnly(2026, 12, 20), (await Rev0()).ResponseDue);
        await _projects.UpdateInfoAsync(_kaya, _pid, "Akıllı Sensör Platformu 2", "Örnek Müşteri");
        Assert.Equal(("Akıllı Sensör Platformu 2", "Örnek Müşteri"), ((await Rev0()).ProjectName, (await Rev0()).Client));
        await Assert.ThrowsAsync<ProjectException>(() => _projects.UpdateInfoAsync(_kaya, _pid, " ", "Örnek Müşteri"));
    }

    [Fact]
    public async Task A_table_a_rev_uses_cannot_be_removed()
    {
        await _revs.SaveCostAsync(_kaya, _pid, 0, DesignRev3((await Rev0()).Version));
        var catalog = new CostCast.Infrastructure.Catalog.CatalogService(_db, TimeProvider.System);
        var t = await catalog.AddTableAsync(1, new DateOnly(2027, 1, 1), [.. Enumerable.Range(1, 5).Select(x => new CostCast.Infrastructure.Catalog.TitleCostEntryRow(x, 100_000m))]);
        await _revs.DecideTitleCostsAsync(_kaya, _pid, 0, useNew: true);
        var ex = await Assert.ThrowsAsync<CostCast.Infrastructure.Catalog.CatalogException>(() => catalog.DeleteTableAsync(1, t.Id));
        Assert.Contains("Rev.0", ex.Message);
        // Back to the old amounts: then it can go, and the Rev no longer asks about it.
        await _revs.DecideTitleCostsAsync(_kaya, _pid, 0, useNew: false);
        await catalog.DeleteTableAsync(1, t.Id);
        Assert.Null((await Rev0()).TitleCostUpdate);
        // A title a Rev uses stays.
        await Assert.ThrowsAsync<CostCast.Infrastructure.Catalog.CatalogException>(() => catalog.DeleteTitleAsync(1, 3));
    }

    [Fact]
    public async Task A_project_nothing_was_sent_from_can_be_deleted()
    {
        await _revs.AddNoteAsync(_kaya, _pid, 0, "Yanlış proje", false);
        await _revs.AddIssueAsync(_kaya, _pid, 0, "Bir konu", null);
        await _projects.DeleteAsync(_kaya, _pid);
        Assert.Empty(_db.Projects);
        Assert.Empty(_db.Revs);
        var log = _db.AuditEntries.Single(a => a.Action == "project.delete");
        Assert.Equal("Akıllı Sensör Platformu · Örnek Müşteri A.Ş.", log.Details);
    }

    [Fact]
    public async Task A_sent_project_stays_and_only_the_latest_draft_rev_goes()
    {
        await MakeReadyToSend();
        await _revs.SendAsync(_kaya, _pid, 0, new DateOnly(2026, 12, 3));
        var ex = await Assert.ThrowsAsync<ProjectException>(() => _projects.DeleteAsync(_kaya, _pid));
        Assert.Contains("İptal edildi", ex.Message);
        await Assert.ThrowsAsync<RevException>(() => _revs.DeleteLatestDraftAsync(_kaya, _pid, 0)); // sent, and Rev.0

        await _revs.OpenNextAsync(_kaya, _pid, new NewRevRequest(RevKind.PriceOnly, "Yanlışlıkla açıldı", 0, true, null));
        await _revs.AddIssueAsync(_kaya, _pid, 1, "Rev.1'de açılan konu", null);
        await _revs.DeleteLatestDraftAsync(_kaya, _pid, 1);
        var r0 = await Rev0();
        Assert.Equal([0], r0.RevNumbers);
        Assert.True(r0.IsLatest);
        Assert.Equal(0, Assert.Single(r0.Issues).RevNumber); // the issue moved to Rev.0
        Assert.Contains(_db.AuditEntries, a => a.Action == "rev.delete" && a.Details!.StartsWith("Rev.1"));
        // A project with a sent Rev that was unlocked again still stays.
        await _revs.UnlockAsync(_kaya, _pid, 0, "Yanlış belge");
        await Assert.ThrowsAsync<ProjectException>(() => _projects.DeleteAsync(_kaya, _pid));
    }

    [Fact]
    public async Task A_pm_of_another_project_cannot_change_or_delete_anything_here()
    {
        var iid = await _revs.AddIssueAsync(_kaya, _pid, 0, "Bir konu", null);
        var nid = await _revs.AddNoteAsync(_kaya, _pid, 0, "Bir not", false);
        var u = new User { Account = @"kurum\sarslan", DisplayName = "S. Arslan", Roles = UserRoles.ProjectManager };
        _db.Users.Add(u);
        await _db.SaveChangesAsync();
        var stranger = new Actor(u.Id, u.Roles);

        await Assert.ThrowsAsync<ProjectException>(() => _projects.DeleteAsync(stranger, _pid));
        await Assert.ThrowsAsync<ProjectException>(() => _projects.UpdateInfoAsync(stranger, _pid, "Başka ad", "Başka müşteri"));
        foreach (var call in new Func<Task>[] {
            () => _revs.DeleteLatestDraftAsync(stranger, _pid, 0),
            () => _revs.UpdateRevInfoAsync(stranger, _pid, 0, null, new DateOnly(2026, 12, 20)),
            () => _revs.UpdateIssueAsync(stranger, _pid, iid, "Değişti", null),
            () => _revs.DeleteIssueAsync(stranger, _pid, iid),
            () => _revs.UpdateNoteAsync(stranger, _pid, 0, nid, "Değişti"),
            () => _revs.DeleteNoteAsync(stranger, _pid, 0, nid) })
            Assert.Equal(404, (await Assert.ThrowsAsync<RevException>(call)).Status);

        Assert.Single(_db.Projects);
        Assert.Equal(("Bir konu", "Bir not"), ((await Rev0()).Issues.Single().Text, (await Rev0()).Notes.Single(n => n.Id == nid).Text));
    }

    [Fact]
    public async Task A_reply_date_before_the_request_and_unevaluated_articles_on_rev0_are_caught()
    {
        // Rev.0 came in on 3 Dec (the test clock); a reply date before it is a typing mistake.
        var ex = await Assert.ThrowsAsync<RevException>(() => _revs.UpdateRevInfoAsync(_kaya, _pid, 0, null, new DateOnly(2026, 12, 1)));
        Assert.Contains("önce olamaz", ex.Message);
        await _revs.UpdateRevInfoAsync(_kaya, _pid, 0, null, new DateOnly(2026, 12, 3));

        // A Rev saved earlier with such a date is not stuck: saving it unchanged is allowed, only a new early date is not.
        _db.Revs.Single(r => r.ProjectId == _pid && r.Number == 0).ResponseDue = new DateOnly(2026, 11, 20);
        await _db.SaveChangesAsync();
        await _revs.UpdateRevInfoAsync(_kaya, _pid, 0, null, new DateOnly(2026, 11, 20));
        await Assert.ThrowsAsync<RevException>(() => _revs.UpdateRevInfoAsync(_kaya, _pid, 0, null, new DateOnly(2026, 11, 21)));

        // An article added by hand on Rev.0 is a step to finish before sending, as on later Revs.
        Assert.DoesNotContain((await Rev0()).Checklist, c => c.Key == "articles");
        var cid = await _revs.AddContractChangeAsync(_kaya, _pid, 0, new NewContractChange("7.2", "Ödeme", "Yeni metin", null, null));
        Assert.False((await Rev0()).Checklist.Single(c => c.Key == "articles").Done);
        await _revs.SetImpactAsync(_kaya, _pid, 0, cid, ChangeImpact.No, null);
        Assert.True((await Rev0()).Checklist.Single(c => c.Key == "articles").Done);
    }
}
