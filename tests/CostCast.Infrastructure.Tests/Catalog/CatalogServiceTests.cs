using CostCast.Domain.Model;
using CostCast.Infrastructure.Catalog;
using CostCast.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace CostCast.Infrastructure.Tests.Catalog;

public class CatalogServiceTests
{
    private readonly CostCastDbContext _db;
    private readonly CatalogService _svc;
    private const int Actor = 1;

    public CatalogServiceTests()
    {
        _db = new(new DbContextOptionsBuilder<CostCastDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        _db.Database.EnsureCreated(); // loads the reference data (titles, 1 Tem 2026 table, defaults)
        _svc = new CatalogService(_db, TimeProvider.System);
    }

    private static List<TitleCostEntryRow> Plus15() =>
    [
        new(1, 109_250m), new(2, 135_700m), new(3, 163_300m), new(4, 193_200m), new(5, 225_400m)
    ];

    [Fact]
    public async Task Reference_data_is_loaded()
    {
        Assert.Equal(5, (await _svc.TitlesAsync()).Count);
        var t = Assert.Single(await _svc.TablesAsync());
        Assert.Equal(new DateOnly(2026, 7, 1), t.EffectiveFrom);
        Assert.Equal(118_000m, t.Entries.Single(e => e.TitleId == 2).MonthlyCost);
        Assert.Equal(43m, (await _svc.RatesAsync()).UsdRate);
    }

    [Fact]
    public async Task New_table_is_added_and_saved_tables_stay_unchanged()
    {
        var row = await _svc.AddTableAsync(Actor, new DateOnly(2027, 1, 1), Plus15());

        Assert.Equal(new DateOnly(2027, 1, 1), row.EffectiveFrom);
        var tables = await _svc.TablesAsync();
        Assert.Equal(2, tables.Count);
        Assert.Equal(118_000m, tables[0].Entries.Single(e => e.TitleId == 2).MonthlyCost);
        Assert.Equal(135_700m, tables[1].Entries.Single(e => e.TitleId == 2).MonthlyCost);
        Assert.Contains(_db.AuditEntries, a => a.Action == "title-costs.add");
    }

    [Fact]
    public async Task New_table_must_start_on_the_first_day_after_the_latest_table()
    {
        var ex1 = await Assert.ThrowsAsync<CatalogException>(() => _svc.AddTableAsync(Actor, new DateOnly(2027, 1, 15), Plus15()));
        Assert.Contains("ayın ilk günü", ex1.Message);
        var ex2 = await Assert.ThrowsAsync<CatalogException>(() => _svc.AddTableAsync(Actor, new DateOnly(2026, 7, 1), Plus15()));
        Assert.Contains("sonra başlamalı", ex2.Message);
    }

    [Fact]
    public async Task Every_title_needs_a_positive_cost()
    {
        var entries = Plus15();
        entries[0] = entries[0] with { MonthlyCost = 0 };
        await Assert.ThrowsAsync<CatalogException>(() => _svc.AddTableAsync(Actor, new DateOnly(2027, 1, 1), entries));
        await Assert.ThrowsAsync<CatalogException>(() => _svc.AddTableAsync(Actor, new DateOnly(2027, 1, 1), Plus15().Take(4).ToList()));
    }

    [Fact]
    public async Task New_title_gets_a_cost_in_the_latest_table_and_names_are_unique()
    {
        // The cost is entered in USD; the seed table is TL, so it is stored at the default rate.
        var t = await _svc.AddTitleAsync(Actor, "Proje Asistanı", 2_000m);

        Assert.False(t.Predefined);
        var rate = (await _svc.RatesAsync()).UsdRate;
        Assert.Equal(Math.Round(2_000m * rate, 2), (await _svc.TablesAsync())[0].Entries.Single(e => e.TitleId == t.Id).MonthlyCost);
        var ex = await Assert.ThrowsAsync<CatalogException>(() => _svc.AddTitleAsync(Actor, "PROJE ASİSTANI", 1m));
        Assert.Equal("Bu adla bir unvan zaten var.", ex.Message);
    }

    [Fact]
    public async Task New_title_gets_a_cost_in_every_table()
    {
        // The table in effect today (TL) and a later one (USD): the page opens on the first, so it needs the amount too.
        await _svc.AddTableAsync(Actor, new DateOnly(2027, 1, 1), Plus15());
        var t = await _svc.AddTitleAsync(Actor, "Proje Asistanı", 2_000m);
        var tables = await _svc.TablesAsync();
        Assert.Equal(Math.Round(2_000m * 43m, 2), tables[0].Entries.Single(e => e.TitleId == t.Id).MonthlyCost);
        Assert.Equal(2_000m, tables[1].Entries.Single(e => e.TitleId == t.Id).MonthlyCost);
    }

    [Fact]
    public async Task Titles_and_units_can_be_renamed_and_removed_while_unused()
    {
        var t = await _svc.AddTitleAsync(Actor, "Proje Asistan", 2_000m);
        Assert.Equal("Proje Asistanı", (await _svc.RenameTitleAsync(Actor, t.Id, " Proje Asistanı ")).Name);
        Assert.Equal("Bu adla bir unvan zaten var.", (await Assert.ThrowsAsync<CatalogException>(() => _svc.RenameTitleAsync(Actor, t.Id, "araştırmacı"))).Message);
        // A standard title stays; one a Rev uses stays (its name can still be fixed).
        await Assert.ThrowsAsync<CatalogException>(() => _svc.DeleteTitleAsync(Actor, 1));
        await _svc.DeleteTitleAsync(Actor, t.Id);
        Assert.DoesNotContain(await _svc.TitlesAsync(), x => x.Id == t.Id);
        Assert.DoesNotContain((await _svc.TablesAsync())[0].Entries, e => e.TitleId == t.Id);

        var u = await _svc.AddUnitAsync(Actor, "Sistem Mühendisligi");
        Assert.Equal("Sistem Mühendisliği", (await _svc.RenameUnitAsync(Actor, u.Id, "Sistem Mühendisliği")).Name);
        await _svc.DeleteUnitAsync(Actor, u.Id);
        Assert.DoesNotContain(await _svc.UnitsAsync(), x => x.Id == u.Id);
        Assert.Contains(_db.AuditEntries, a => a.Action == "title.rename");
        Assert.Contains(_db.AuditEntries, a => a.Action == "unit.delete");
    }

    [Fact]
    public async Task Only_the_latest_unused_table_can_be_removed()
    {
        var first = (await _svc.TablesAsync())[0].Id;
        await Assert.ThrowsAsync<CatalogException>(() => _svc.DeleteTableAsync(Actor, first)); // the only table
        var later = await _svc.AddTableAsync(Actor, new DateOnly(2027, 1, 1), Plus15());
        await Assert.ThrowsAsync<CatalogException>(() => _svc.DeleteTableAsync(Actor, first)); // not the latest
        await _svc.DeleteTableAsync(Actor, later.Id);
        Assert.Single(await _svc.TablesAsync());
        Assert.Contains(_db.AuditEntries, a => a.Action == "title-costs.delete");
    }

    [Fact]
    public async Task Units_are_unique_ignoring_case()
    {
        await _svc.AddUnitAsync(Actor, "Sistem Mühendisliği");
        await Assert.ThrowsAsync<CatalogException>(() => _svc.AddUnitAsync(Actor, "sistem mühendisliği"));
        await Assert.ThrowsAsync<CatalogException>(() => _svc.AddUnitAsync(Actor, "Yazılım Geliştirme"));
    }

    [Fact]
    public async Task Default_rates_are_validated_and_saved()
    {
        var r = await _svc.SaveRatesAsync(Actor, new DefaultRates(Raises(12, 12), 30, 7, 15, 44.25m, new DateOnly(2026, 12, 10)));
        Assert.Equal(44.25m, r.UsdRate);
        await Assert.ThrowsAsync<CatalogException>(() => _svc.SaveRatesAsync(Actor, new DefaultRates(Raises(12, 12), 30, 7, 15, 0, new DateOnly(2026, 12, 10))));
        await Assert.ThrowsAsync<CatalogException>(() => _svc.SaveRatesAsync(Actor, new DefaultRates(Raises(12, 12), 120, 7, 15, 43, new DateOnly(2026, 12, 10))));
    }

    /// <summary>Ocak and Temmuz percents, other months 0.</summary>
    private static List<decimal> Raises(decimal ocak, decimal temmuz) => [ocak, 0, 0, 0, 0, 0, temmuz, 0, 0, 0, 0, 0];

    [Fact]
    public async Task Default_raises_have_a_percent_per_month()
    {
        Assert.Equal(Raises(12, 12), (await _svc.RatesAsync()).SalaryRaises);
        var r = await _svc.SaveRatesAsync(Actor, new DefaultRates(Raises(10, 8), 30, 7, 15, 43, new DateOnly(2026, 12, 10)));
        Assert.Equal(Raises(10, 8), r.SalaryRaises);
        // No raise at all is allowed (the screen says so).
        r = await _svc.SaveRatesAsync(Actor, new DefaultRates(Raises(0, 0), 30, 7, 15, 43, new DateOnly(2026, 12, 10)));
        Assert.All(r.SalaryRaises, p => Assert.Equal(0m, p));

        var ex = await Assert.ThrowsAsync<CatalogException>(() => _svc.SaveRatesAsync(Actor, new DefaultRates(Raises(10, 150), 30, 7, 15, 43, new DateOnly(2026, 12, 10))));
        Assert.Equal("Temmuz: maaş artışı %0 ile %100 arasında olmalı.", ex.Message);
        ex = await Assert.ThrowsAsync<CatalogException>(() => _svc.SaveRatesAsync(Actor, new DefaultRates([10m], 30, 7, 15, 43, new DateOnly(2026, 12, 10))));
        Assert.Equal("Maaş artışı için 12 ayın oranı gönderilmeli.", ex.Message);
    }
}
