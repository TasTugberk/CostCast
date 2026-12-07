using CostCast.Domain.Model;
using CostCast.Infrastructure.AzureDevOps;
using CostCast.Infrastructure.Catalog;
using CostCast.Infrastructure.Data;
using CostCast.Infrastructure.Projects;
using CostCast.Infrastructure.Revs;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace CostCast.Infrastructure.Tests.Revs;

/// <summary>
/// Everything is entered and calculated in USD. Title-cost tables saved before the switch are TL: each Rev converts
/// them at its own rate, so a Rev's TL equivalent stays what it was.
/// </summary>
public class TlTableTests
{
    private readonly CostCastDbContext _db;
    private readonly RevService _revs;
    private readonly CatalogService _catalog;
    private readonly Actor _kaya;
    private readonly int _pid;

    public TlTableTests()
    {
        _db = new(new DbContextOptionsBuilder<CostCastDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        _db.Database.EnsureCreated(); // the installation table (1 Tem 2026) is TL
        var clock = new FixedClock(new DateTimeOffset(2026, 12, 7, 9, 0, 0, TimeSpan.Zero));
        _revs = new RevService(_db, new FakeAzureDevOpsClient(Options.Create(new AzureDevOpsOptions())), clock);
        _catalog = new CatalogService(_db, clock);
        var u = new User { Account = "kurum\\ekaya", DisplayName = "E. Kaya", Roles = UserRoles.ProjectManager };
        _db.Users.Add(u);
        _db.SaveChanges();
        _kaya = new Actor(u.Id, UserRoles.ProjectManager);
        _pid = new ProjectService(_db, new RevCalculator(_db), clock)
            .CreateAsync(_kaya, new NewProject("P", "M", new DateOnly(2027, 1, 1), 12, [u.Id], [1], RevKind.Contract, null, null)).Result;
    }

    private static PersonnelLineDto Line() => new(null, 1, 2, 1, 0, 12, 100, null); // 1 Uzman Araştırmacı, 12 months

    private async Task<RevDetail> SetRate(decimal rate)
    {
        var r = await _revs.GetAsync(_kaya, _pid, 0);
        var a = r.Assumptions;
        await _revs.SaveAssumptionsAsync(_kaya, _pid, 0, new SaveAssumptionsRequest(r.Version, null, null, null, a.SalaryRaises, a.PriceIncreasePercent,
            a.KurumPayiPercent, a.TolerancePercent, rate, a.UsdRateDate));
        return await _revs.GetAsync(_kaya, _pid, 0);
    }

    [Fact]
    public async Task A_tl_table_is_converted_at_the_revs_rate_so_the_tl_equivalent_stays_the_same()
    {
        Assert.Equal(Currencies.Try, (await _catalog.TablesAsync()).Single().Currency);
        var r = await _revs.GetAsync(_kaya, _pid, 0);
        await _revs.SaveCostAsync(_kaya, _pid, 0, new SaveCostRequest(r.Version, [Line()], []));
        var at43 = await SetRate(43m);
        var personnelUsd = at43.Cost.Personnel;

        // The same table read as USD gives the TL numbers: USD × rate must equal them.
        _db.TitleCostTables.Single().Currency = Currencies.Usd;
        await _db.SaveChangesAsync();
        var inTl = (await _revs.GetAsync(_kaya, _pid, 0)).Cost.Personnel;
        Assert.Equal(Math.Round(inTl, 6), Math.Round(personnelUsd * 43m, 6));
        Assert.True(inTl > 1_000_000m && personnelUsd < 50_000m);
    }

    [Fact]
    public async Task A_rates_change_moves_the_usd_cost_of_a_tl_table_but_not_of_usd_prices()
    {
        var r = await _revs.GetAsync(_kaya, _pid, 0);
        await _revs.SaveCostAsync(_kaya, _pid, 0, new SaveCostRequest(r.Version, [Line()], [new(null, "", null, 10_000m, 0, null, 3)]));
        var at43 = await SetRate(43m);
        var at50 = await SetRate(50m);
        Assert.Equal(Math.Round(at43.Cost.Personnel * 43m / 50m, 6), Math.Round(at50.Cost.Personnel, 6)); // TL salaries cost fewer dollars
        Assert.Equal(at43.Cost.Other, at50.Cost.Other);                                                 // USD prices do not move
    }

    [Fact]
    public async Task New_title_cost_tables_are_in_usd()
    {
        var t = await _catalog.AddTableAsync(1, new DateOnly(2027, 1, 1), [new(1, 2_300m), new(2, 2_900m), new(3, 3_500m), new(4, 4_100m), new(5, 4_800m)]);
        Assert.Equal(Currencies.Usd, t.Currency);

        // A Rev that switches to it is priced in USD as entered, whatever its rate.
        await _revs.DecideTitleCostsAsync(_kaya, _pid, 0, useNew: true);
        var r = await _revs.GetAsync(_kaya, _pid, 0);
        await _revs.SaveCostAsync(_kaya, _pid, 0, new SaveCostRequest(r.Version, [Line()], []));
        var cost = (await SetRate(43m)).Cost.Personnel;
        Assert.Equal(cost, (await SetRate(50m)).Cost.Personnel);
        Assert.True(cost > 12 * 2_900m); // raises after 1 Oca 2027
    }
}
