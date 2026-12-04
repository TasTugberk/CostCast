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
        var t = await _svc.AddTitleAsync(Actor, "Proje Asistanı", 72_000m);

        Assert.False(t.Predefined);
        Assert.Equal(72_000m, (await _svc.TablesAsync())[0].Entries.Single(e => e.TitleId == t.Id).MonthlyCost);
        var ex = await Assert.ThrowsAsync<CatalogException>(() => _svc.AddTitleAsync(Actor, "PROJE ASİSTANI", 1m));
        Assert.Equal("Bu adla bir unvan zaten var.", ex.Message);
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
        var r = await _svc.SaveRatesAsync(Actor, new DefaultRates(12, 30, 7, 15, 44.25m, new DateOnly(2026, 12, 10)));
        Assert.Equal(44.25m, r.UsdRate);
        await Assert.ThrowsAsync<CatalogException>(() => _svc.SaveRatesAsync(Actor, new DefaultRates(12, 30, 7, 15, 0, new DateOnly(2026, 12, 10))));
        await Assert.ThrowsAsync<CatalogException>(() => _svc.SaveRatesAsync(Actor, new DefaultRates(120, 30, 7, 15, 43, new DateOnly(2026, 12, 10))));
    }

    [Fact]
    public async Task Default_raise_months_are_saved_and_kept_when_not_sent()
    {
        Assert.Equal([1, 7], (await _svc.RatesAsync()).SalaryRaiseMonths);
        var r = await _svc.SaveRatesAsync(Actor, new DefaultRates(12, 30, 7, 15, 43, new DateOnly(2026, 12, 10), [9, 3]));
        Assert.Equal([3, 9], r.SalaryRaiseMonths);
        // An older page that doesn't send the months keeps them.
        r = await _svc.SaveRatesAsync(Actor, new DefaultRates(13, 30, 7, 15, 43, new DateOnly(2026, 12, 10)));
        Assert.Equal([3, 9], r.SalaryRaiseMonths);
        var ex = await Assert.ThrowsAsync<CatalogException>(() => _svc.SaveRatesAsync(Actor, new DefaultRates(12, 30, 7, 15, 43, new DateOnly(2026, 12, 10), [])));
        Assert.Equal("Maaş artışı için en az bir ay seçin.", ex.Message);
    }
}
