using CostCast.Domain.Model;
using CostCast.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace CostCast.Infrastructure.Catalog;

/// <summary>A rule was broken; the message is shown to the user as is (Turkish).</summary>
public sealed class CatalogException(string message) : Exception(message);

public sealed record TitleCostEntryRow(int TitleId, decimal MonthlyCost);
public sealed record TitleCostTableRow(int Id, DateOnly EffectiveFrom, DateTimeOffset SavedAt, string? SavedBy, List<TitleCostEntryRow> Entries);
public sealed record TitleRow(int Id, string Name, bool Predefined, int SortOrder);
public sealed record UnitRow(int Id, string Name);
/// <param name="SalaryRaiseMonths">Calendar months 1–12 of salary raises; null in a request keeps the current months.</param>
public sealed record DefaultRates(decimal SalaryRaisePercent, decimal PriceIncreasePercent, decimal KurumPayiPercent, decimal TolerancePercent, decimal UsdRate, DateOnly UsdRateDate,
    List<int>? SalaryRaiseMonths = null);

/// <summary>
/// Unvanlar ve Maliyetler: titles, units, dated title-cost tables and the defaults new Revs start with.
/// Saved tables are never edited; new amounts are saved as a new table valid from a later month.
/// </summary>
public sealed class CatalogService(CostCastDbContext db, TimeProvider clock)
{
    public async Task<List<TitleRow>> TitlesAsync(CancellationToken ct = default) =>
        await db.Titles.OrderBy(t => t.SortOrder).Select(t => new TitleRow(t.Id, t.Name, t.Predefined, t.SortOrder)).ToListAsync(ct);

    public async Task<List<UnitRow>> UnitsAsync(CancellationToken ct = default) =>
        await db.Units.Where(u => u.Active).OrderBy(u => u.Name).Select(u => new UnitRow(u.Id, u.Name)).ToListAsync(ct);

    public async Task<List<TitleCostTableRow>> TablesAsync(CancellationToken ct = default) =>
        await db.TitleCostTables.OrderBy(t => t.EffectiveFrom)
            .Select(t => new TitleCostTableRow(t.Id, t.EffectiveFrom, t.SavedAt, t.SavedBy != null ? t.SavedBy.DisplayName : null,
                t.Entries.OrderBy(e => e.TitleId).Select(e => new TitleCostEntryRow(e.TitleId, e.MonthlyCost)).ToList()))
            .ToListAsync(ct);

    /// <summary>Saves new amounts valid from <paramref name="effectiveFrom"/> (first day of a month, later than the latest table).</summary>
    public async Task<TitleCostTableRow> AddTableAsync(int actorId, DateOnly effectiveFrom, IReadOnlyList<TitleCostEntryRow> entries, CancellationToken ct = default)
    {
        if (effectiveFrom.Day != 1) throw new CatalogException("Geçerlilik başlangıcı ayın ilk günü olmalı.");
        var latest = await db.TitleCostTables.OrderByDescending(t => t.EffectiveFrom).Select(t => (DateOnly?)t.EffectiveFrom).FirstOrDefaultAsync(ct);
        if (latest is { } l && effectiveFrom <= l)
            throw new CatalogException($"Yeni tablo, son kayıtlı tablodan ({l:dd.MM.yyyy}) sonra başlamalı.");

        var titleIds = await db.Titles.Select(t => t.Id).ToListAsync(ct);
        var given = entries.ToDictionary(e => e.TitleId, e => e.MonthlyCost);
        var missing = titleIds.Where(id => !given.TryGetValue(id, out var c) || c <= 0).ToList();
        if (missing.Count > 0) throw new CatalogException("Her unvan için sıfırdan büyük bir aylık maliyet girin.");
        if (given.Keys.Except(titleIds).Any()) throw new CatalogException("Tanımlı olmayan bir unvan var.");

        var table = new TitleCostTable
        {
            EffectiveFrom = effectiveFrom, SavedAt = clock.GetUtcNow(), SavedById = actorId,
            Entries = titleIds.Select(id => new TitleCostEntry { TitleId = id, MonthlyCost = Math.Round(given[id], 2) }).ToList()
        };
        db.TitleCostTables.Add(table);
        Audit(actorId, "title-costs.add", $"{effectiveFrom:yyyy-MM-dd} · {titleIds.Count} unvan");
        await db.SaveChangesAsync(ct);
        return (await TablesAsync(ct)).Single(t => t.Id == table.Id);
    }

    /// <summary>A new title becomes selectable in all projects; its cost is added to the latest table.</summary>
    public async Task<TitleRow> AddTitleAsync(int actorId, string name, decimal monthlyCost, CancellationToken ct = default)
    {
        name = (name ?? "").Trim();
        if (name.Length == 0) throw new CatalogException("Unvan adını girin.");
        if (monthlyCost <= 0) throw new CatalogException("Aylık maliyet sıfırdan büyük olmalı.");
        var lower = name.ToLower(Domain.Formatting.Tr.Culture);
        var names = await db.Titles.Select(t => t.Name).ToListAsync(ct);
        if (names.Any(n => n.ToLower(Domain.Formatting.Tr.Culture) == lower)) throw new CatalogException("Bu adla bir unvan zaten var.");

        var latest = await db.TitleCostTables.Include(t => t.Entries).OrderByDescending(t => t.EffectiveFrom).FirstOrDefaultAsync(ct)
            ?? throw new CatalogException("Önce bir unvan maliyetleri tablosu kaydedin.");
        var title = new Title { Name = name, SortOrder = (await db.Titles.MaxAsync(t => (int?)t.SortOrder, ct) ?? 0) + 1 };
        db.Titles.Add(title);
        await db.SaveChangesAsync(ct);
        latest.Entries.Add(new TitleCostEntry { TitleId = title.Id, MonthlyCost = Math.Round(monthlyCost, 2) });
        Audit(actorId, "title.add", $"{name} · {monthlyCost}");
        await db.SaveChangesAsync(ct);
        return new TitleRow(title.Id, title.Name, false, title.SortOrder);
    }

    public async Task<UnitRow> AddUnitAsync(int actorId, string name, CancellationToken ct = default)
    {
        name = (name ?? "").Trim();
        if (name.Length == 0) throw new CatalogException("Birim adını girin.");
        var lower = name.ToLower(Domain.Formatting.Tr.Culture);
        var names = await db.Units.Select(u => u.Name).ToListAsync(ct);
        if (names.Any(n => n.ToLower(Domain.Formatting.Tr.Culture) == lower)) throw new CatalogException("Bu adla bir birim zaten var.");
        var unit = new Unit { Name = name };
        db.Units.Add(unit);
        Audit(actorId, "unit.add", name);
        await db.SaveChangesAsync(ct);
        return new UnitRow(unit.Id, unit.Name);
    }

    public async Task<DefaultRates> RatesAsync(CancellationToken ct = default)
    {
        var s = await db.Settings.SingleAsync(ct);
        return new DefaultRates(s.SalaryRaisePercent, s.PriceIncreasePercent, s.KurumPayiPercent, s.TolerancePercent, s.UsdRate, s.UsdRateDate,
            Domain.Costing.RaiseMonths.ToList(s.SalaryRaiseMonths));
    }

    /// <summary>Defaults for new Revs. Existing Revs keep their own values.</summary>
    public async Task<DefaultRates> SaveRatesAsync(int actorId, DefaultRates r, CancellationToken ct = default)
    {
        static bool Pct(decimal v) => v >= 0 && v <= 100;
        if (!Pct(r.SalaryRaisePercent) || !Pct(r.PriceIncreasePercent) || !Pct(r.KurumPayiPercent) || !Pct(r.TolerancePercent))
            throw new CatalogException("Oranlar %0 ile %100 arasında olmalı.");
        if (r.UsdRate <= 0) throw new CatalogException("Döviz kuru sıfırdan büyük olmalı.");
        int? raiseMonths = null;
        if (r.SalaryRaiseMonths is not null)
            raiseMonths = Domain.Costing.RaiseMonths.FromList(r.SalaryRaiseMonths) ?? throw new CatalogException("Maaş artışı için en az bir ay seçin.");

        var s = await db.Settings.SingleAsync(ct);
        if (raiseMonths is { } rm) s.SalaryRaiseMonths = rm;
        s.SalaryRaisePercent = r.SalaryRaisePercent;
        s.PriceIncreasePercent = r.PriceIncreasePercent;
        s.KurumPayiPercent = r.KurumPayiPercent;
        s.TolerancePercent = r.TolerancePercent;
        s.UsdRate = r.UsdRate;
        s.UsdRateDate = r.UsdRateDate;
        Audit(actorId, "settings.rates", $"maaş %{r.SalaryRaisePercent} ({Domain.Costing.RaiseMonths.Describe(s.SalaryRaiseMonths)}) · fiyat %{r.PriceIncreasePercent} · kurum %{r.KurumPayiPercent} · tolerans %{r.TolerancePercent} · USD {r.UsdRate} ({r.UsdRateDate:yyyy-MM-dd})");
        await db.SaveChangesAsync(ct);
        return await RatesAsync(ct);
    }

    private void Audit(int actorId, string action, string details) =>
        db.AuditEntries.Add(new AuditEntry { At = clock.GetUtcNow(), UserId = actorId, Action = action, Entity = "Catalog", Details = details });
}
