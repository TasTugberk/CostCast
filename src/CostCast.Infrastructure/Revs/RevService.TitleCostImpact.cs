using CostCast.Domain.Model;
using CostCast.Infrastructure.Catalog;
using Microsoft.EntityFrameworkCore;

namespace CostCast.Infrastructure.Revs;

/// <param name="OfferNow">The Rev's offer today, with the title costs it uses.</param>
/// <param name="OfferWithNew">Its offer if it moved to the new table (what "Güncel unvan maliyetlerine geç" would give).</param>
public sealed record TitleCostImpactDto(int ProjectId, string ProjectName, int RevNumber, decimal OfferNow, decimal OfferWithNew);

public sealed partial class RevService
{
    /// <summary>
    /// Before a new title-cost table is saved: what it would do to the offer of every draft Rev of an open project.
    /// Nothing is saved. A title left out of <paramref name="entries"/> keeps the latest table's amount.
    /// </summary>
    public async Task<List<TitleCostImpactDto>> TitleCostImpactAsync(DateOnly effectiveFrom, IReadOnlyList<TitleCostEntryRow> entries, CancellationToken ct = default)
    {
        var tables = await Tables(ct);
        if (tables.Count == 0 || effectiveFrom <= tables[^1].EffectiveFrom) return [];
        var latest = tables[^1];
        var given = entries.Where(e => e.MonthlyCost > 0).ToDictionary(e => e.TitleId, e => e.MonthlyCost);
        // The screen sends every title; a missing one keeps the latest amount when that table is in USD too.
        var costs = new Dictionary<int, decimal>(given);
        if (latest.Currency == Currencies.Usd)
            foreach (var (id, c) in latest.Costs) costs.TryAdd(id, c);
        var candidate = new TitleCostTableRef(0, effectiveFrom, costs, Currencies.Usd);
        var withNew = tables.Append(candidate).ToList();

        var units = await db.Units.AsNoTracking().ToDictionaryAsync(u => u.Id, u => u.Name, ct);
        var revs = await db.Revs.AsNoTracking().Include(r => r.Project).Include(r => r.PersonnelLines).Include(r => r.OtherCostLines).AsSplitQuery()
            .Where(r => r.Status == RevStatus.Draft && r.Project!.Status == ProjectStatus.Open && r.PersonnelLines.Any())
            .ToListAsync(ct);
        return revs.Select(r =>
            {
                var pinned = tables.FirstOrDefault(t => t.Id == r.Assumptions.TitleCostTableId) ?? latest;
                return new TitleCostImpactDto(r.ProjectId, r.Project!.Name, r.Number,
                    Math.Round(Calculate(r, tables, pinned, units).Offer, MidpointRounding.AwayFromZero),
                    Math.Round(Calculate(r, withNew, candidate, units).Offer, MidpointRounding.AwayFromZero));
            })
            .OrderBy(x => x.OfferWithNew - x.OfferNow).ThenBy(x => x.ProjectName).ThenBy(x => x.RevNumber)
            .ToList();
    }
}
