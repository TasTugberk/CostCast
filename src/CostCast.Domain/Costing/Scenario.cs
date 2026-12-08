namespace CostCast.Domain.Costing;

/// <summary>
/// A "what if" for one Rev (Pazarlık): a different project duration, different head counts and work ratios (çalışma
/// oranı, %) per personnel line and different prices per other cost. Keys are the Rev's line ids. Lines without an entry stay as they are; 0 removes
/// a line. Scenarios never change the Rev until they are applied.
/// </summary>
/// <param name="Ratios">Work ratio per personnel line, 1–100. Missing in scenarios saved before ratios could change.</param>
public sealed record ScenarioChanges(int? DurationMonths, IReadOnlyDictionary<int, int> People, IReadOnlyDictionary<int, decimal> Prices,
    IReadOnlyDictionary<int, decimal>? Ratios = null)
{
    public static readonly ScenarioChanges None = new(null, new Dictionary<int, int>(), new Dictionary<int, decimal>(), new Dictionary<int, decimal>());

    /// <summary>Ratios, never null (not serialized: Ratios is).</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public IReadOnlyDictionary<int, decimal> WorkRatios => Ratios ?? Empty;
    private static readonly Dictionary<int, decimal> Empty = new();

    /// <summary>True when the scenario changes nothing compared to the given lines.</summary>
    public bool IsEmptyFor(int baseDuration, IEnumerable<(int Id, PersonnelRow Row)> rows, IEnumerable<(int Id, OtherCost Item)> others) =>
        (DurationMonths ?? baseDuration) == baseDuration
        && rows.All(r => (!People.TryGetValue(r.Id, out var n) || n == r.Row.People) && (!WorkRatios.TryGetValue(r.Id, out var w) || w == r.Row.WorkRatioPercent))
        && others.All(o => !Prices.TryGetValue(o.Id, out var p) || p == o.Item.Price);
}

/// <summary>A personnel line or other cost as it would be in the scenario; Row/Item is null when the scenario removes it.</summary>
public sealed record ScenarioRow(int Id, PersonnelRow? Row);
public sealed record ScenarioOther(int Id, OtherCost? Item);

public sealed record ScenarioLines(int DurationMonths, IReadOnlyList<ScenarioRow> Rows, IReadOnlyList<ScenarioOther> Others)
{
    public IEnumerable<PersonnelRow> KeptRows => Rows.Where(r => r.Row is not null).Select(r => r.Row!);
    public IEnumerable<OtherCost> KeptOthers => Others.Where(o => o.Item is not null).Select(o => o.Item!);
}

public static class ScenarioBuilder
{
    public const int MinDuration = 1, MaxDuration = 120, MaxPeople = 99;
    public const decimal MinRatio = 1, MaxRatio = 100;

    /// <summary>
    /// The Rev's lines with the scenario applied. A shorter or longer project keeps the same team: every line's
    /// start month, length and every purchase month move in proportion (24 → 20 months: month 12 becomes month 10).
    /// </summary>
    public static ScenarioLines Apply(int baseDuration, IReadOnlyList<(int Id, PersonnelRow Row)> rows, IReadOnlyList<(int Id, OtherCost Item)> others, ScenarioChanges changes)
    {
        var duration = changes.DurationMonths ?? baseDuration;
        if (duration is < MinDuration or > MaxDuration) throw new ArgumentOutOfRangeException(nameof(changes), $"Süre {MinDuration}–{MaxDuration} ay olmalı.");
        // Multiply before dividing: 21 × 20 / 24 is exactly 17.5 (rounds to 18), 21 × (20 / 24) is not.
        int Scale(int month) => duration == baseDuration ? month : (int)Math.Round((decimal)month * duration / baseDuration, MidpointRounding.AwayFromZero);

        var outRows = rows.Select(r =>
        {
            var people = changes.People.TryGetValue(r.Id, out var n) ? n : r.Row.People;
            if (people is < 0 or > MaxPeople) throw new ArgumentOutOfRangeException(nameof(changes), $"Kişi sayısı 0–{MaxPeople} olmalı.");
            if (people == 0) return new ScenarioRow(r.Id, null);
            var ratio = changes.WorkRatios.TryGetValue(r.Id, out var w) ? w : r.Row.WorkRatioPercent;
            if (ratio is < MinRatio or > MaxRatio) throw new ArgumentOutOfRangeException(nameof(changes), $"Çalışma oranı %{MinRatio:0}–%{MaxRatio:0} olmalı.");
            var start = Math.Min(duration - 1, Scale(r.Row.StartMonth));
            var months = Math.Max(1, Scale(r.Row.Months));
            return new ScenarioRow(r.Id, r.Row with { People = people, WorkRatioPercent = ratio, StartMonth = start, Months = months });
        }).ToList();

        var outOthers = others.Select(o =>
        {
            var price = changes.Prices.TryGetValue(o.Id, out var p) ? p : o.Item.Price;
            if (price < 0) throw new ArgumentOutOfRangeException(nameof(changes), "Fiyat negatif olamaz.");
            if (price == 0) return new ScenarioOther(o.Id, null);
            return new ScenarioOther(o.Id, o.Item with { Price = price, PurchaseMonth = Math.Min(duration - 1, Scale(o.Item.PurchaseMonth)) });
        }).ToList();

        return new ScenarioLines(duration, outRows, outOthers);
    }
}
