namespace CostCast.Domain.Costing;

/// <summary>One side of a comparison: a Rev's assumptions and lines.</summary>
public sealed record CompareInput(CostAssumptions Assumptions, IReadOnlyList<PersonnelRow> Rows, IReadOnlyList<OtherCost> Others);

/// <summary>A line of the earlier Rev and the line it became in the later Rev (null when added or removed).</summary>
public sealed record LinePair(int? BeforeIndex, int? AfterIndex);

public enum CompareItemKind
{
    /// <summary>A personnel line the PM added, removed or changed.</summary>
    Personnel,
    /// <summary>An other-cost line the PM added, removed or changed.</summary>
    Other,
    /// <summary>Project start, duration and price date (set by the PM in Varsayımlar).</summary>
    Schedule,
    /// <summary>Title costs, salary raise and price increase rates (mostly updated by the institution).</summary>
    Rates,
    /// <summary>Kurum payı and tolerans.</summary>
    Shares
}

public enum LineChange { Added, Removed, Changed, Unchanged }

/// <param name="Impact">Effect on the offer amount in whole TL, kurum payı and tolerans included.</param>
public sealed record CompareItem(CompareItemKind Kind, LineChange Change, int? BeforeIndex, int? AfterIndex, decimal Impact);

/// <param name="Difference">Rounded later offer minus rounded earlier offer (the amounts users see).</param>
/// <param name="Items">Changed lines first, then schedule, rates and shares. Their impacts add up exactly to <see cref="Difference"/>.</param>
public sealed record RevComparison(CostResult Before, CostResult After, decimal Difference, IReadOnlyList<CompareItem> Items);

/// <summary>
/// Explains the difference between two Revs' offers step by step, so every TL is accounted for:
/// 1. each changed line, priced with the earlier Rev's assumptions;
/// 2. the schedule (start, duration, price date) moved to the later Rev's;
/// 3. the rates (title costs, salary raise, price increase) moved to the later Rev's;
/// 4. kurum payı and tolerans moved to the later Rev's.
/// Steps 1–3 include the earlier Rev's kurum payı and tolerans, so an item shows its full effect on the offer.
/// </summary>
public static class RevComparer
{
    public static RevComparison Compare(CompareInput a, CompareInput b, IReadOnlyList<LinePair> rowPairs, IReadOnlyList<LinePair> otherPairs)
    {
        var aa = a.Assumptions;
        var bb = b.Assumptions;
        // The later Rev's schedule with the earlier Rev's rates and shares.
        var schedule = aa with { ProjectStart = bb.ProjectStart, DurationMonths = bb.DurationMonths, PriceDate = bb.PriceDate };

        var before = CostEngine.Calculate(aa, a.Rows, a.Others);
        var afterAtA = CostEngine.Calculate(aa, b.Rows, b.Others);
        var afterAtSchedule = CostEngine.Calculate(schedule, b.Rows, b.Others);
        var after = CostEngine.Calculate(bb, b.Rows, b.Others);
        var factor = 1m + (aa.KurumPayiPercent + aa.TolerancePercent) / 100m;

        var raw = new List<(CompareItem Item, decimal Value)>();
        foreach (var p in rowPairs)
        {
            var ra = p.BeforeIndex is { } i ? a.Rows[i] : null;
            var rb = p.AfterIndex is { } j ? b.Rows[j] : null;
            var change = Change(ra, rb);
            if (change == LineChange.Unchanged) continue;
            var value = ((p.AfterIndex is { } jj ? afterAtA.Rows[jj].Cost : 0) - (p.BeforeIndex is { } ii ? before.Rows[ii].Cost : 0)) * factor;
            raw.Add((new CompareItem(CompareItemKind.Personnel, change, p.BeforeIndex, p.AfterIndex, 0), value));
        }
        foreach (var p in otherPairs)
        {
            var oa = p.BeforeIndex is { } i ? a.Others[i] : null;
            var ob = p.AfterIndex is { } j ? b.Others[j] : null;
            var change = Change(oa, ob);
            if (change == LineChange.Unchanged) continue;
            var value = ((p.AfterIndex is { } jj ? afterAtA.Others[jj].Cost : 0) - (p.BeforeIndex is { } ii ? before.Others[ii].Cost : 0)) * factor;
            raw.Add((new CompareItem(CompareItemKind.Other, change, p.BeforeIndex, p.AfterIndex, 0), value));
        }

        var scheduleSame = aa.ProjectStart == bb.ProjectStart && aa.DurationMonths == bb.DurationMonths && aa.PriceDate == bb.PriceDate;
        var ratesSame = aa.SalaryRaisePercent == bb.SalaryRaisePercent && aa.SalaryRaiseMonths == bb.SalaryRaiseMonths
            && aa.PriceIncreasePercent == bb.PriceIncreasePercent && SameTables(aa.TitleCostTables, bb.TitleCostTables);
        var sharesSame = aa.KurumPayiPercent == bb.KurumPayiPercent && aa.TolerancePercent == bb.TolerancePercent;
        raw.Add((new CompareItem(CompareItemKind.Schedule, scheduleSame ? LineChange.Unchanged : LineChange.Changed, null, null, 0), (afterAtSchedule.Cost - afterAtA.Cost) * factor));
        raw.Add((new CompareItem(CompareItemKind.Rates, ratesSame ? LineChange.Unchanged : LineChange.Changed, null, null, 0), (after.Cost - afterAtSchedule.Cost) * factor));
        raw.Add((new CompareItem(CompareItemKind.Shares, sharesSame ? LineChange.Unchanged : LineChange.Changed, null, null, 0), after.Offer - after.Cost * factor));

        // Users see rounded amounts, so the items must add up to the rounded difference. The few TL of rounding
        // go to the largest item, where they cannot change what the item says.
        var difference = Round(after.Offer) - Round(before.Offer);
        var rounded = raw.Select(r => Round(r.Value)).ToArray();
        var residual = difference - rounded.Sum();
        if (residual != 0)
        {
            var largest = Enumerable.Range(0, raw.Count).MaxBy(i => Math.Abs(raw[i].Value));
            rounded[largest] += residual;
        }
        var items = raw.Select((r, i) => r.Item with { Impact = rounded[i] }).ToList();
        return new RevComparison(before, after, difference, items);
    }

    private static LineChange Change<T>(T? before, T? after) where T : class =>
        before is null ? LineChange.Added : after is null ? LineChange.Removed : before.Equals(after) ? LineChange.Unchanged : LineChange.Changed;

    private static bool SameTables(IReadOnlyList<TitleCostTable> x, IReadOnlyList<TitleCostTable> y) =>
        x.Count == y.Count && x.Zip(y).All(p => p.First.EffectiveFrom == p.Second.EffectiveFrom);

    private static decimal Round(decimal v) => Math.Round(v, MidpointRounding.AwayFromZero);
}
