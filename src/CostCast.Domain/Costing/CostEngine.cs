namespace CostCast.Domain.Costing;

/// <summary>
/// The one cost calculation every screen uses.
/// <list type="bullet">
/// <item>Personnel: for each month a row is active, people × work ratio × the title's monthly cost in that month.</item>
/// <item>A title's monthly cost comes from the latest title-cost table valid in that month, raised by the salary raise
/// in every chosen raise month (default Ocak and Temmuz) after the table's date, whatever month the project starts.</item>
/// <item>Other costs: price × (1 + yearly increase) ^ (months from the price date to the purchase month / 12).</item>
/// <item>Teklif tutarı = maliyet × (1 + kurum payı + tolerans).</item>
/// </list>
/// </summary>
public static class CostEngine
{
    public static CostResult Calculate(CostAssumptions a, IEnumerable<PersonnelRow> rows, IEnumerable<OtherCost> others)
    {
        ArgumentNullException.ThrowIfNull(a);
        if (a.TitleCostTables.Count == 0) throw new ArgumentException("At least one title-cost table is required.", nameof(a));
        if (a.DurationMonths <= 0) throw new ArgumentOutOfRangeException(nameof(a), "Duration must be positive.");

        var tables = a.TitleCostTables.OrderBy(t => t.EffectiveFrom).ToList();
        var raise = 1m + a.SalaryRaisePercent / 100m;
        var monthPersonnel = new decimal[a.DurationMonths];
        var monthOther = new decimal[a.DurationMonths];

        var rowResults = new List<PersonnelRowResult>();
        foreach (var row in rows)
        {
            if (row.People < 0 || row.Months < 0 || row.StartMonth < 0) throw new ArgumentException($"Invalid personnel row: {row}");
            var share = row.People * row.WorkRatioPercent / 100m;
            var end = Math.Min(a.DurationMonths, row.StartMonth + row.Months); // exclusive
            decimal cost = 0m, personMonths = 0m;
            for (var k = row.StartMonth; k < end; k++)
            {
                var month = a.ProjectStart.AddMonths(k);
                var v = share * MonthlyTitleCost(tables, row.TitleId, month, raise, a.SalaryRaiseMonths);
                cost += v;
                personMonths += share;
                monthPersonnel[k] += v;
            }
            var active = end > row.StartMonth;
            rowResults.Add(new PersonnelRowResult(row, cost, personMonths,
                active ? a.ProjectStart.AddMonths(row.StartMonth) : null,
                active ? a.ProjectStart.AddMonths(end - 1) : null,
                row.StartMonth + row.Months > a.DurationMonths));
        }

        var increase = (double)(1m + a.PriceIncreasePercent / 100m);
        var otherResults = new List<OtherCostResult>();
        foreach (var o in others)
        {
            var month = a.ProjectStart.AddMonths(o.PurchaseMonth);
            var years = month.MonthsSince(a.PriceDate) / 12.0;
            var cost = o.Price * (decimal)Math.Pow(increase, years);
            otherResults.Add(new OtherCostResult(o, cost, month));
            if (o.PurchaseMonth >= 0 && o.PurchaseMonth < a.DurationMonths) monthOther[o.PurchaseMonth] += cost;
        }

        var units = rowResults
            .GroupBy(r => r.Row.Unit)
            .Select(g => new UnitResult(g.Key, g.Sum(r => r.Cost), g.Sum(r => r.PersonMonths), g.Sum(r => r.Row.People)))
            .ToList();
        var months = Enumerable.Range(0, a.DurationMonths)
            .Select(k => new MonthResult(a.ProjectStart.AddMonths(k), monthPersonnel[k], monthOther[k]))
            .ToList();

        var personnel = rowResults.Sum(r => r.Cost);
        var other = otherResults.Sum(o => o.Cost);
        var direct = personnel + other;
        return new CostResult(rowResults, otherResults, units, months, personnel, other,
            direct * a.KurumPayiPercent / 100m, direct * a.TolerancePercent / 100m);
    }

    /// <summary>Monthly cost of one person of a title in a calendar month.</summary>
    public static decimal MonthlyTitleCost(IReadOnlyList<TitleCostTable> tablesByDate, int titleId, YearMonth month, decimal raiseFactor,
        int raiseMonths = RaiseMonths.Default)
    {
        TitleCostTable? table = null;
        foreach (var t in tablesByDate)
            if (t.EffectiveFrom <= month && t.MonthlyCost.ContainsKey(titleId)) table = t;
        // A month before every table: use the earliest table without raises (keeps old Revs calculable).
        table ??= tablesByDate.FirstOrDefault(t => t.MonthlyCost.ContainsKey(titleId))
            ?? throw new KeyNotFoundException($"No title-cost table has title {titleId}.");
        return table.MonthlyCost[titleId] * Pow(raiseFactor, RaisePointsBetween(table.EffectiveFrom, month, raiseMonths));
    }

    /// <summary>Number of raise months (default Ocak and Temmuz) in (from, to].</summary>
    public static int RaisePointsBetween(YearMonth from, YearMonth to, int raiseMonths = RaiseMonths.Default)
    {
        var n = 0;
        for (var i = from.Index + 1; i <= to.Index; i++)
            if (RaiseMonths.Contains(raiseMonths, i % 12 + 1)) n++;
        return n;
    }

    private static decimal Pow(decimal x, int n)
    {
        var r = 1m;
        for (var i = 0; i < n; i++) r *= x;
        return r;
    }
}
