namespace CostCast.Domain.Costing;

/// <summary>One personnel line: N people of a title working part or full time for some months of the project.</summary>
/// <param name="StartMonth">Project month the row starts (0 = first project month).</param>
/// <param name="Months">How many months the row runs; months past the project end are not counted.</param>
/// <param name="WorkRatioPercent">Çalışma oranı, 10–100.</param>
public sealed record PersonnelRow(
    string Unit,
    int TitleId,
    int People,
    int StartMonth,
    int Months,
    decimal WorkRatioPercent = 100m);

/// <summary>A non-personnel cost (equipment, consumables, travel, services) priced at the price date.</summary>
/// <param name="PurchaseMonth">Project month of the purchase (0 = first project month).</param>
public sealed record OtherCost(string Name, decimal Price, int PurchaseMonth);

/// <summary>A title-cost table (unvan maliyetleri): monthly cost per person for each title, valid from a month on.</summary>
public sealed record TitleCostTable(YearMonth EffectiveFrom, IReadOnlyDictionary<int, decimal> MonthlyCost);

/// <summary>The assumptions a Rev is calculated with. Frozen together with the Rev when it is marked as sent.</summary>
/// <param name="ProjectStart">First project month (e.g. Ocak 2027).</param>
/// <param name="DurationMonths">Project duration; personnel months beyond it are ignored.</param>
/// <param name="PriceDate">Month the other-cost prices were taken (offer date, e.g. Aralık 2026).</param>
/// <param name="SalaryRaisePercent">Raise applied in every raise month (<paramref name="SalaryRaiseMonths"/>) after a title-cost table's date.</param>
/// <param name="PriceIncreasePercent">Yearly price increase for other costs, compounded monthly.</param>
/// <param name="TitleCostTables">One or more tables; each month uses the latest table that is already valid.</param>
/// <param name="SalaryRaiseMonths">Calendar months of the raises as a <see cref="RaiseMonths"/> mask (default Ocak and Temmuz).</param>
public sealed record CostAssumptions(
    YearMonth ProjectStart,
    int DurationMonths,
    YearMonth PriceDate,
    decimal SalaryRaisePercent,
    decimal PriceIncreasePercent,
    decimal KurumPayiPercent,
    decimal TolerancePercent,
    IReadOnlyList<TitleCostTable> TitleCostTables,
    int SalaryRaiseMonths = RaiseMonths.Default);
