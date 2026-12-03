using CostCast.Domain.Costing;
using CostCast.Domain.Model;
using CostCast.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using DomainTable = CostCast.Domain.Costing.TitleCostTable;

namespace CostCast.Infrastructure.Projects;

/// <summary>Runs the cost engine for stored Revs. A Rev only uses title-cost tables up to the one it is pinned to.</summary>
public sealed class RevCalculator(CostCastDbContext db)
{
    public async Task<Dictionary<int, CostResult>> CalculateAsync(IReadOnlyCollection<int> revIds, CancellationToken ct = default)
    {
        if (revIds.Count == 0) return [];
        var revs = await db.Revs.AsNoTracking()
            .Include(r => r.PersonnelLines).Include(r => r.OtherCostLines)
            .Where(r => revIds.Contains(r.Id)).ToListAsync(ct);
        var tables = await db.TitleCostTables.AsNoTracking().Include(t => t.Entries).OrderBy(t => t.EffectiveFrom).ToListAsync(ct);
        var units = await db.Units.AsNoTracking().ToDictionaryAsync(u => u.Id, u => u.Name, ct);

        var result = new Dictionary<int, CostResult>();
        foreach (var rev in revs)
        {
            var pinned = tables.FirstOrDefault(t => t.Id == rev.Assumptions.TitleCostTableId) ?? tables.Last();
            var usable = tables.Where(t => t.EffectiveFrom <= pinned.EffectiveFrom)
                .Select(t => new DomainTable(ToMonth(t.EffectiveFrom), t.Entries.ToDictionary(e => e.TitleId, e => e.MonthlyCost)))
                .ToList();
            result[rev.Id] = CostEngine.Calculate(ToAssumptions(rev.Assumptions, usable),
                rev.PersonnelLines.OrderBy(l => l.SortOrder).Select(l =>
                    new PersonnelRow(units.GetValueOrDefault(l.UnitId, "?"), l.TitleId, l.People, l.StartMonth, l.Months, l.WorkRatioPercent)),
                rev.OtherCostLines.OrderBy(o => o.SortOrder).Select(o => new OtherCost(o.Name, o.Price, o.PurchaseMonth)));
        }
        return result;
    }

    public static YearMonth ToMonth(DateOnly d) => new(d.Year, d.Month);

    public static CostAssumptions ToAssumptions(RevAssumptions a, IReadOnlyList<DomainTable> tables) => new(
        ToMonth(a.ProjectStart), a.DurationMonths, ToMonth(a.PriceDate),
        a.SalaryRaisePercent, a.PriceIncreasePercent, a.KurumPayiPercent, a.TolerancePercent, tables);
}
