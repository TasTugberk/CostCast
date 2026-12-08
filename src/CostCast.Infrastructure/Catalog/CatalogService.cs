using CostCast.Domain.Model;
using CostCast.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace CostCast.Infrastructure.Catalog;

/// <summary>A rule was broken; the message is shown to the user as is (Turkish).</summary>
public sealed class CatalogException(string message) : Exception(message);

public sealed record TitleCostEntryRow(int TitleId, decimal MonthlyCost);
/// <param name="Currency">USD; TRY for tables saved before the switch to USD (each Rev converts them at its own rate).</param>
public sealed record TitleCostTableRow(int Id, DateOnly EffectiveFrom, DateTimeOffset SavedAt, string? SavedBy, List<TitleCostEntryRow> Entries, string Currency);
public sealed record TitleRow(int Id, string Name, bool Predefined, int SortOrder);
public sealed record UnitRow(int Id, string Name);
/// <param name="Lines">Other cost lines (all Revs) that use the category; a used category cannot be deleted.</param>
public sealed record CategoryRow(int Id, string Name, bool Active, int Lines);
/// <param name="SalaryRaises">Salary raise percent of each calendar month, Ocak first (12 values; 0 = no raise).</param>
public sealed record DefaultRates(List<decimal> SalaryRaises, decimal PriceIncreasePercent, decimal KurumPayiPercent, decimal TolerancePercent, decimal UsdRate, DateOnly UsdRateDate);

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
                t.Entries.OrderBy(e => e.TitleId).Select(e => new TitleCostEntryRow(e.TitleId, e.MonthlyCost)).ToList(), t.Currency))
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
            EffectiveFrom = effectiveFrom, SavedAt = clock.GetUtcNow(), SavedById = actorId, Currency = Currencies.Usd,
            Entries = titleIds.Select(id => new TitleCostEntry { TitleId = id, MonthlyCost = Math.Round(given[id], 2) }).ToList()
        };
        db.TitleCostTables.Add(table);
        Audit(actorId, "title-costs.add", $"{effectiveFrom:yyyy-MM-dd} · {titleIds.Count} unvan · USD");
        await db.SaveChangesAsync(ct);
        return (await TablesAsync(ct)).Single(t => t.Id == table.Id);
    }

    /// <summary>
    /// A new title becomes selectable in all projects. Its cost goes into every table, so a Rev on any table can use it
    /// and the table in effect today shows it (a TL table gets it at the default rate).
    /// </summary>
    public async Task<TitleRow> AddTitleAsync(int actorId, string name, decimal monthlyCost, CancellationToken ct = default)
    {
        name = (name ?? "").Trim();
        if (name.Length == 0) throw new CatalogException("Unvan adını girin.");
        if (monthlyCost <= 0) throw new CatalogException("Aylık maliyet sıfırdan büyük olmalı.");
        var lower = name.ToLower(Domain.Formatting.Tr.Culture);
        var names = await db.Titles.Select(t => t.Name).ToListAsync(ct);
        if (names.Any(n => n.ToLower(Domain.Formatting.Tr.Culture) == lower)) throw new CatalogException("Bu adla bir unvan zaten var.");

        var tables = await db.TitleCostTables.Include(t => t.Entries).ToListAsync(ct);
        if (tables.Count == 0) throw new CatalogException("Önce bir unvan maliyetleri tablosu kaydedin.");
        var title = new Title { Name = name, SortOrder = (await db.Titles.MaxAsync(t => (int?)t.SortOrder, ct) ?? 0) + 1 };
        db.Titles.Add(title);
        await db.SaveChangesAsync(ct);
        // The cost is always entered in USD. A TL table (saved before the switch to USD) gets it at the default rate.
        var rate = (await db.Settings.SingleAsync(ct)).UsdRate;
        foreach (var t in tables)
            t.Entries.Add(new TitleCostEntry { TitleId = title.Id, MonthlyCost = Math.Round(t.Currency == Currencies.Try ? monthlyCost * rate : monthlyCost, 2) });
        Audit(actorId, "title.add", $"{name} · {Domain.Formatting.Tr.Usd(monthlyCost)}");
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

    /// <summary>Fixes a title's name; the new name shows in every Rev, sent ones too.</summary>
    public async Task<TitleRow> RenameTitleAsync(int actorId, int id, string name, CancellationToken ct = default)
    {
        var title = await db.Titles.FirstOrDefaultAsync(t => t.Id == id, ct) ?? throw new CatalogException("Unvan bulunamadı.");
        name = (name ?? "").Trim();
        if (name.Length == 0) throw new CatalogException("Unvan adını girin.");
        if (name.Length > 200) throw new CatalogException("Unvan adı en fazla 200 karakter olabilir.");
        var lower = name.ToLower(Domain.Formatting.Tr.Culture);
        if ((await db.Titles.Where(t => t.Id != id).Select(t => t.Name).ToListAsync(ct)).Any(n => n.ToLower(Domain.Formatting.Tr.Culture) == lower))
            throw new CatalogException("Bu adla bir unvan zaten var.");
        if (title.Name != name)
        {
            Audit(actorId, "title.rename", $"{title.Name} → {name}");
            title.Name = name;
            await db.SaveChangesAsync(ct);
        }
        return new TitleRow(title.Id, title.Name, title.Predefined, title.SortOrder);
    }

    /// <summary>Removes a title added by mistake: one no Rev uses (its amounts go from every table). The five standard titles stay.</summary>
    public async Task DeleteTitleAsync(int actorId, int id, CancellationToken ct = default)
    {
        var title = await db.Titles.FirstOrDefaultAsync(t => t.Id == id, ct) ?? throw new CatalogException("Unvan bulunamadı.");
        if (title.Predefined) throw new CatalogException("Standart unvanlar silinemez; yalnızca sonradan eklenen unvanlar silinebilir.");
        if (await db.Set<PersonnelLine>().AnyAsync(l => l.TitleId == id, ct))
            throw new CatalogException($"{title.Name} bir Rev'in maliyet hesabında kullanılıyor; silinemez. Adını düzeltebilirsiniz.");
        db.RemoveRange(await db.Set<TitleCostEntry>().Where(e => e.TitleId == id).ToListAsync(ct));
        db.Titles.Remove(title);
        Audit(actorId, "title.delete", title.Name);
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Fixes a unit's name; the new name shows in every project and Rev.</summary>
    public async Task<UnitRow> RenameUnitAsync(int actorId, int id, string name, CancellationToken ct = default)
    {
        var unit = await db.Units.FirstOrDefaultAsync(u => u.Id == id, ct) ?? throw new CatalogException("Birim bulunamadı.");
        name = (name ?? "").Trim();
        if (name.Length == 0) throw new CatalogException("Birim adını girin.");
        if (name.Length > 200) throw new CatalogException("Birim adı en fazla 200 karakter olabilir.");
        var lower = name.ToLower(Domain.Formatting.Tr.Culture);
        if ((await db.Units.Where(u => u.Id != id).Select(u => u.Name).ToListAsync(ct)).Any(n => n.ToLower(Domain.Formatting.Tr.Culture) == lower))
            throw new CatalogException("Bu adla bir birim zaten var.");
        if (unit.Name != name)
        {
            Audit(actorId, "unit.rename", $"{unit.Name} → {name}");
            unit.Name = name;
            await db.SaveChangesAsync(ct);
        }
        return new UnitRow(unit.Id, unit.Name);
    }

    /// <summary>Removes a unit added by mistake: one no project and no Rev uses.</summary>
    public async Task DeleteUnitAsync(int actorId, int id, CancellationToken ct = default)
    {
        var unit = await db.Units.FirstOrDefaultAsync(u => u.Id == id, ct) ?? throw new CatalogException("Birim bulunamadı.");
        if (await db.Set<ProjectUnit>().AnyAsync(u => u.UnitId == id, ct) || await db.Set<PersonnelLine>().AnyAsync(l => l.UnitId == id, ct))
            throw new CatalogException($"{unit.Name} bir projede kullanılıyor; silinemez. Adını düzeltebilirsiniz.");
        db.Units.Remove(unit);
        Audit(actorId, "unit.delete", unit.Name);
        await db.SaveChangesAsync(ct);
    }

    /// <summary>
    /// Removes the latest table when it was saved by mistake and no Rev uses it. A draft Rev that moved to it goes back
    /// to its earlier amounts first; a decision made against it is cleared.
    /// </summary>
    public async Task DeleteTableAsync(int actorId, int id, CancellationToken ct = default)
    {
        var tables = await db.TitleCostTables.OrderBy(t => t.EffectiveFrom).ToListAsync(ct);
        var table = tables.FirstOrDefault(t => t.Id == id) ?? throw new CatalogException("Tablo bulunamadı.");
        if (tables.Count == 1) throw new CatalogException("Tek tablo silinemez.");
        if (table != tables[^1]) throw new CatalogException("Yalnızca en son kaydedilen tablo silinebilir.");
        var using_ = await db.Revs.Where(r => r.Assumptions.TitleCostTableId == id).Include(r => r.Project)
            .Select(r => r.Project!.Name + " Rev." + r.Number).ToListAsync(ct);
        if (using_.Count > 0)
            throw new CatalogException($"Bu tabloyu {using_.Count} Rev kullanıyor ({string.Join(", ", using_.Take(3))}{(using_.Count > 3 ? "…" : "")}); silinemez. "
                + "Bu Rev'ler taslaksa önce onlarda eski tutarlara dönün.");
        foreach (var r in await db.Revs.Where(r => r.TitleCostDecisionTableId == id).ToListAsync(ct))
            (r.UsesNewTitleCosts, r.TitleCostDecisionTableId, r.TitleCostBaseTableId) = (null, null, null);
        db.TitleCostTables.Remove(table);
        Audit(actorId, "title-costs.delete", $"{table.EffectiveFrom:yyyy-MM-dd} tablosu");
        await db.SaveChangesAsync(ct);
    }

    // ---------------------------------------------------------------- Diğer gider kategorileri (admins)

    /// <summary>All categories in their order; <c>Lines</c> = how many other cost lines (all Revs) use each.</summary>
    public async Task<List<CategoryRow>> CategoriesAsync(CancellationToken ct = default)
    {
        var used = await db.Set<OtherCostLine>().GroupBy(o => o.CategoryId).Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.Count, ct);
        return (await db.OtherCostCategories.AsNoTracking().OrderBy(c => c.SortOrder).ThenBy(c => c.Id).ToListAsync(ct))
            .Select(c => new CategoryRow(c.Id, c.Name, c.Active, used.GetValueOrDefault(c.Id))).ToList();
    }

    public async Task<CategoryRow> AddCategoryAsync(int actorId, string name, CancellationToken ct = default)
    {
        name = await UniqueCategoryName(name, null, ct);
        var c = new OtherCostCategory { Name = name, SortOrder = (await db.OtherCostCategories.MaxAsync(x => (int?)x.SortOrder, ct) ?? 0) + 1 };
        db.OtherCostCategories.Add(c);
        Audit(actorId, "category.add", name);
        await db.SaveChangesAsync(ct);
        return (await CategoriesAsync(ct)).Single(x => x.Id == c.Id);
    }

    /// <summary>Renames a category or makes it passive/active. A renamed category is renamed in every Rev, sent ones too.</summary>
    public async Task<CategoryRow> UpdateCategoryAsync(int actorId, int id, string name, bool active, CancellationToken ct = default)
    {
        var c = await db.OtherCostCategories.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw new CatalogException("Kategori bulunamadı.");
        name = await UniqueCategoryName(name, id, ct);
        if (!active && c.Active && !await db.OtherCostCategories.AnyAsync(x => x.Active && x.Id != id, ct))
            throw new CatalogException("En az bir kategori kullanımda kalmalı.");
        var changes = new List<string>();
        if (c.Name != name) changes.Add($"{c.Name} → {name}");
        if (c.Active != active) changes.Add(active ? "kullanıma açıldı" : "pasif");
        (c.Name, c.Active) = (name, active);
        if (changes.Count > 0) Audit(actorId, "category.update", $"{name}: {string.Join(", ", changes)}");
        await db.SaveChangesAsync(ct);
        return (await CategoriesAsync(ct)).Single(x => x.Id == id);
    }

    /// <summary>Moves a category one place up (-1) or down (+1); the order is the order of lists and charts.</summary>
    public async Task<List<CategoryRow>> MoveCategoryAsync(int actorId, int id, int direction, CancellationToken ct = default)
    {
        var all = await db.OtherCostCategories.OrderBy(c => c.SortOrder).ThenBy(c => c.Id).ToListAsync(ct);
        var i = all.FindIndex(c => c.Id == id);
        if (i < 0) throw new CatalogException("Kategori bulunamadı.");
        var j = i + Math.Sign(direction);
        if (j >= 0 && j < all.Count)
        {
            (all[i], all[j]) = (all[j], all[i]);
            for (var k = 0; k < all.Count; k++) all[k].SortOrder = k + 1;
            await db.SaveChangesAsync(ct);
        }
        return await CategoriesAsync(ct);
    }

    /// <summary>Only an unused category can be deleted; a used one can be made passive instead.</summary>
    public async Task DeleteCategoryAsync(int actorId, int id, CancellationToken ct = default)
    {
        var c = await db.OtherCostCategories.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw new CatalogException("Kategori bulunamadı.");
        var used = await db.Set<OtherCostLine>().CountAsync(o => o.CategoryId == id, ct);
        if (used > 0) throw new CatalogException($"\"{c.Name}\" {used} gider kaleminde kullanılıyor; silinemez. Yeni kalemlerde çıkmaması için pasif yapın.");
        if (c.Active && !await db.OtherCostCategories.AnyAsync(x => x.Active && x.Id != id, ct))
            throw new CatalogException("En az bir kategori kullanımda kalmalı.");
        db.OtherCostCategories.Remove(c);
        Audit(actorId, "category.delete", c.Name);
        await db.SaveChangesAsync(ct);
    }

    private async Task<string> UniqueCategoryName(string? name, int? exceptId, CancellationToken ct)
    {
        name = (name ?? "").Trim();
        if (name.Length == 0) throw new CatalogException("Kategori adını girin.");
        if (name.Length > 120) throw new CatalogException("Kategori adı en fazla 120 karakter olabilir.");
        var lower = name.ToLower(Domain.Formatting.Tr.Culture);
        var names = await db.OtherCostCategories.Where(c => c.Id != exceptId).Select(c => c.Name).ToListAsync(ct);
        if (names.Any(n => n.ToLower(Domain.Formatting.Tr.Culture) == lower)) throw new CatalogException("Bu adla bir kategori zaten var.");
        return name;
    }

    public async Task<DefaultRates> RatesAsync(CancellationToken ct = default)
    {
        var s = await db.Settings.SingleAsync(ct);
        return new DefaultRates([.. s.SalaryRaises.Percents], s.PriceIncreasePercent, s.KurumPayiPercent, s.TolerancePercent, s.UsdRate, s.UsdRateDate);
    }

    /// <summary>Defaults for new Revs. Existing Revs keep their own values.</summary>
    public async Task<DefaultRates> SaveRatesAsync(int actorId, DefaultRates r, CancellationToken ct = default)
    {
        static bool Pct(decimal v) => v >= 0 && v <= 100;
        if (!Pct(r.PriceIncreasePercent) || !Pct(r.KurumPayiPercent) || !Pct(r.TolerancePercent))
            throw new CatalogException("Oranlar %0 ile %100 arasında olmalı.");
        if (!Domain.Costing.RaiseSchedule.TryCreate(r.SalaryRaises, out var raises, out var raiseError)) throw new CatalogException(raiseError);
        if (r.UsdRate <= 0) throw new CatalogException("Döviz kuru sıfırdan büyük olmalı.");

        var s = await db.Settings.SingleAsync(ct);
        s.SalaryRaises = raises;
        s.PriceIncreasePercent = r.PriceIncreasePercent;
        s.KurumPayiPercent = r.KurumPayiPercent;
        s.TolerancePercent = r.TolerancePercent;
        s.UsdRate = r.UsdRate;
        s.UsdRateDate = r.UsdRateDate;
        Audit(actorId, "settings.rates", $"maaş {raises.Describe()} · fiyat %{r.PriceIncreasePercent} · kurum %{r.KurumPayiPercent} · tolerans %{r.TolerancePercent} · USD {r.UsdRate} ({r.UsdRateDate:yyyy-MM-dd})");
        await db.SaveChangesAsync(ct);
        return await RatesAsync(ct);
    }

    private void Audit(int actorId, string action, string details) =>
        db.AuditEntries.Add(new AuditEntry { At = clock.GetUtcNow(), UserId = actorId, Action = action, Entity = "Catalog", Details = details });
}
