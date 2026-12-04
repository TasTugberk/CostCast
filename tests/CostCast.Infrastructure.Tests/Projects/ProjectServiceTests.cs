using CostCast.Domain.Model;
using CostCast.Infrastructure.Data;
using CostCast.Infrastructure.Projects;
using Microsoft.EntityFrameworkCore;

namespace CostCast.Infrastructure.Tests.Projects;

public class ProjectServiceTests
{
    private readonly CostCastDbContext _db;
    private readonly ProjectService _svc;
    private readonly Actor _kaya, _arslan, _yildiz, _lead;

    public ProjectServiceTests()
    {
        _db = new(new DbContextOptionsBuilder<CostCastDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        _db.Database.EnsureCreated();
        _svc = new ProjectService(_db, new RevCalculator(_db), TimeProvider.System);
        _kaya = Add("kurum\\ekaya", "E. Kaya", UserRoles.ProjectManager);
        _arslan = Add("kurum\\sarslan", "S. Arslan", UserRoles.ProjectManager);
        _yildiz = Add("kurum\\myildiz", "M. Yıldız", UserRoles.ProjectManager);
        _lead = Add("kurum\\ademir", "A. Demir", UserRoles.TeamLead);
    }

    private Actor Add(string account, string name, UserRoles roles)
    {
        var u = new User { Account = account, DisplayName = name, Roles = roles };
        _db.Users.Add(u);
        _db.SaveChanges();
        return new Actor(u.Id, roles);
    }

    private NewProject Req(string name, params int[] pms) =>
        new(name, "Örnek Müşteri A.Ş.", new DateOnly(2027, 1, 1), 24, [.. pms], [1, 2, 4], RevKind.Contract, new DateOnly(2026, 12, 12), null);

    [Fact]
    public async Task Creating_a_project_opens_rev0_with_default_rates_and_latest_title_costs()
    {
        var id = await _svc.CreateAsync(_kaya, Req("Akıllı Sensör Platformu", _kaya.Id, _arslan.Id));

        var p = await _svc.GetAsync(_kaya, id);
        Assert.Equal("us", p.State);
        Assert.Equal(["E. Kaya", "S. Arslan"], p.Pms.Select(x => x.Name));
        var rev = Assert.Single(p.Revs);
        Assert.Equal(0, rev.Number);
        Assert.Equal(RevStatus.Draft, rev.Status);
        Assert.Equal(0m, rev.Offer);
        var stored = _db.Revs.Single();
        Assert.Equal(Domain.Costing.RaiseSchedule.Default, stored.Assumptions.SalaryRaises); // from the default rates
        Assert.Equal(43m, stored.Assumptions.UsdRate);
        Assert.Equal(1, stored.Assumptions.TitleCostTableId);
        Assert.Equal(100m, _db.Set<PaymentPlanItem>().Sum(x => x.Percent));
    }

    [Fact]
    public async Task A_pm_who_creates_a_project_is_always_one_of_its_pms()
    {
        var id = await _svc.CreateAsync(_kaya, Req("Test Altyapısı", _arslan.Id));
        var p = await _svc.GetAsync(_kaya, id);
        Assert.Contains(p.Pms, x => x.Id == _kaya.Id);
        Assert.Equal(2, p.Pms.Count);
    }

    [Fact]
    public async Task At_most_two_active_pms()
    {
        var ex = await Assert.ThrowsAsync<ProjectException>(() => _svc.CreateAsync(_lead, Req("X", _kaya.Id, _arslan.Id, _yildiz.Id)));
        Assert.Equal("Bir projede en fazla iki proje yöneticisi olabilir.", ex.Message);
        await Assert.ThrowsAsync<ProjectException>(() => _svc.CreateAsync(_lead, Req("Y", _lead.Id))); // team lead without PM role
    }

    [Fact]
    public async Task Pms_see_only_their_projects_team_leads_see_all()
    {
        await _svc.CreateAsync(_kaya, Req("A", _kaya.Id, _arslan.Id));
        await _svc.CreateAsync(_arslan, Req("B", _arslan.Id));
        await _svc.CreateAsync(_lead, Req("C", _yildiz.Id));

        Assert.Equal(["A"], (await _svc.ListAsync(_kaya)).Select(p => p.Name));
        Assert.Equal(["A", "B"], (await _svc.ListAsync(_arslan)).Select(p => p.Name).Order());
        Assert.Equal(3, (await _svc.ListAsync(_lead)).Count);
        Assert.Equal(["A", "B"], (await _svc.ListAsync(_lead, _arslan.Id)).Select(p => p.Name).Order());
    }

    [Fact]
    public async Task Other_pms_projects_look_like_they_do_not_exist()
    {
        var id = await _svc.CreateAsync(_arslan, Req("Gizli", _arslan.Id));
        var ex = await Assert.ThrowsAsync<ProjectException>(() => _svc.GetAsync(_kaya, id));
        Assert.True(ex.NotFound);
    }

    [Fact]
    public async Task Pm_can_add_a_second_pm_but_not_remove_themselves()
    {
        var id = await _svc.CreateAsync(_kaya, Req("A", _kaya.Id));
        await _svc.SetPmsAsync(_kaya, id, [_kaya.Id, _yildiz.Id]);
        Assert.Equal(2, (await _svc.GetAsync(_kaya, id)).Pms.Count);

        await Assert.ThrowsAsync<ProjectException>(() => _svc.SetPmsAsync(_kaya, id, [_yildiz.Id]));
        await _svc.SetPmsAsync(_lead, id, [_yildiz.Id]); // a team lead can
        await Assert.ThrowsAsync<ProjectException>(() => _svc.GetAsync(_kaya, id));
    }

    [Fact]
    public async Task Closing_rules()
    {
        var id = await _svc.CreateAsync(_kaya, Req("A", _kaya.Id));

        var won = await Assert.ThrowsAsync<ProjectException>(() => _svc.CloseAsync(_kaya, id, ProjectStatus.Won, null, null));
        Assert.Contains("gönderilmiş bir Rev", won.Message);
        await Assert.ThrowsAsync<ProjectException>(() => _svc.CloseAsync(_kaya, id, ProjectStatus.Lost, " ", null));

        await _svc.CloseAsync(_kaya, id, ProjectStatus.Lost, "Fiyat", "rakip %18 daha düşük");
        var p = await _svc.GetAsync(_kaya, id);
        Assert.Equal("lost", p.State);
        Assert.Equal("Fiyat", p.OutcomeReason);

        await _svc.ReopenAsync(_kaya, id);
        Assert.Equal("us", (await _svc.GetAsync(_kaya, id)).State);
    }

    [Fact]
    public async Task Validation_messages()
    {
        Assert.Equal("Proje adını girin.", (await Assert.ThrowsAsync<ProjectException>(() => _svc.CreateAsync(_kaya, Req(" ", _kaya.Id)))).Message);
        await _svc.CreateAsync(_kaya, Req("A", _kaya.Id));
        Assert.Contains("aynı adda", (await Assert.ThrowsAsync<ProjectException>(() => _svc.CreateAsync(_kaya, Req("A", _kaya.Id)))).Message);
        await Assert.ThrowsAsync<ProjectException>(() => _svc.CreateAsync(_kaya, Req("B", _kaya.Id) with { UnitIds = [] }));
        await Assert.ThrowsAsync<ProjectException>(() => _svc.CreateAsync(_kaya, Req("C", _kaya.Id) with { FirstRevKind = RevKind.PriceOnly }));
    }
}
