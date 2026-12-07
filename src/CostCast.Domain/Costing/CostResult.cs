namespace CostCast.Domain.Costing;

public sealed record PersonnelRowResult(PersonnelRow Row, decimal Cost, decimal PersonMonths, YearMonth? FirstMonth, YearMonth? LastMonth, bool RunsPastProjectEnd);

public sealed record OtherCostResult(OtherCost Item, decimal Cost, YearMonth PurchaseMonth);

public sealed record UnitResult(string Unit, decimal Cost, decimal PersonMonths, int People);

public sealed record MonthResult(YearMonth Month, decimal Personnel, decimal Other);

/// <summary>Other costs of one category, in the order the category first appears.</summary>
public sealed record CategoryResult(int CategoryId, decimal Cost);

/// <summary>Everything the screens show for a Rev. Amounts are unrounded; round only for display.</summary>
public sealed record CostResult(
    IReadOnlyList<PersonnelRowResult> Rows,
    IReadOnlyList<OtherCostResult> Others,
    IReadOnlyList<UnitResult> Units,
    IReadOnlyList<MonthResult> Months,
    decimal Personnel,
    decimal Other,
    decimal KurumPayi,
    decimal Tolerance)
{
    /// <summary>Maliyet: personnel + other costs.</summary>
    public decimal Cost => Personnel + Other;

    /// <summary>Other costs added up per category.</summary>
    public IReadOnlyList<CategoryResult> Categories => Others.GroupBy(o => o.Item.CategoryId).Select(g => new CategoryResult(g.Key, g.Sum(o => o.Cost))).ToList();

    /// <summary>Teklif tutarı: cost + kurum payı + tolerans.</summary>
    public decimal Offer => Cost + KurumPayi + Tolerance;

    public decimal PersonMonths => Rows.Sum(r => r.PersonMonths);

    public int People => Rows.Sum(r => r.Row.People);
}
