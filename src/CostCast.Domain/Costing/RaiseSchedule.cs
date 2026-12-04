using System.Globalization;
using CostCast.Domain.Formatting;

namespace CostCast.Domain.Costing;

/// <summary>
/// Salary raises by calendar month: the percent applied to every title in that month, every year
/// (e.g. Ocak %10, Temmuz %8). 0 means no raise in that month. Immutable; equal when all twelve percents are equal.
/// </summary>
public sealed class RaiseSchedule : IEquatable<RaiseSchedule>
{
    private static readonly string[] Names = ["Ocak", "Şubat", "Mart", "Nisan", "Mayıs", "Haziran", "Temmuz", "Ağustos", "Eylül", "Ekim", "Kasım", "Aralık"];
    private readonly decimal[] _percents;

    /// <param name="percents">Twelve percents, Ocak first; each 0–100.</param>
    public RaiseSchedule(IEnumerable<decimal> percents)
    {
        _percents = percents.ToArray();
        if (_percents.Length != 12) throw new ArgumentException("Twelve monthly percents are required.", nameof(percents));
        if (_percents.Any(p => p is < 0 or > 100)) throw new ArgumentOutOfRangeException(nameof(percents), "Each percent must be 0–100.");
    }

    public static RaiseSchedule None { get; } = new(new decimal[12]);

    /// <summary>The same percent in the given months (1–12).</summary>
    public static RaiseSchedule Of(decimal percent, params int[] months) =>
        new(Enumerable.Range(1, 12).Select(m => months.Contains(m) ? percent : 0m));

    /// <summary>%12 in Ocak and Temmuz: the institution's usual schedule before months could have their own percent.</summary>
    public static RaiseSchedule Default { get; } = Of(12m, 1, 7);

    /// <summary>Checks twelve percents typed by a user; the message is Turkish, for the screen.</summary>
    public static bool TryCreate(IReadOnlyList<decimal>? percents, out RaiseSchedule schedule, out string error)
    {
        schedule = None;
        error = "";
        if (percents is null || percents.Count != 12) { error = "Maaş artışı için 12 ayın oranı gönderilmeli."; return false; }
        for (var i = 0; i < 12; i++)
            if (percents[i] is < 0 or > 100) { error = $"{Names[i]}: maaş artışı %0 ile %100 arasında olmalı."; return false; }
        schedule = new RaiseSchedule(percents);
        return true;
    }

    /// <summary>Percent of a month, 1 = Ocak.</summary>
    public decimal this[int month] => _percents[month - 1];

    public IReadOnlyList<decimal> Percents => _percents;

    public bool IsEmpty => _percents.All(p => p == 0);

    /// <summary>Months that have a raise, in calendar order.</summary>
    public IEnumerable<int> Months => Enumerable.Range(1, 12).Where(m => this[m] != 0);

    /// <summary>Multiplier from the month after <paramref name="from"/> up to and including <paramref name="to"/>.</summary>
    public decimal FactorBetween(YearMonth from, YearMonth to)
    {
        var f = 1m;
        for (var i = from.Index + 1; i <= to.Index; i++)
        {
            var p = _percents[i % 12];
            if (p != 0) f *= 1m + p / 100m;
        }
        return f;
    }

    /// <summary>The raises of one year together, e.g. Ocak %10 and Temmuz %8 → 18,8.</summary>
    public decimal YearlyPercent => (_percents.Aggregate(1m, (f, p) => f * (1m + p / 100m)) - 1m) * 100m;

    /// <summary>Every raise month <paramref name="points"/> higher (sensitivity); months without a raise stay at 0.</summary>
    public RaiseSchedule Plus(decimal points) => new(_percents.Select(p => p == 0 ? 0 : Math.Min(100, p + points)));

    /// <summary>"Ocak %10, Temmuz %8"; "artış yok" when no month has a raise.</summary>
    public string Describe() => IsEmpty ? "artış yok" : string.Join(", ", Months.Select(m => Names[m - 1] + " " + Tr.Percent(this[m])));

    /// <summary>Stored form: twelve invariant numbers separated by ';'.</summary>
    public string Serialize() => string.Join(';', _percents.Select(p => p.ToString(CultureInfo.InvariantCulture)));

    public static RaiseSchedule Parse(string stored) =>
        new(stored.Split(';').Select(s => decimal.Parse(s, NumberStyles.Number, CultureInfo.InvariantCulture)));

    public bool Equals(RaiseSchedule? other) => other is not null && _percents.SequenceEqual(other._percents);
    public override bool Equals(object? obj) => Equals(obj as RaiseSchedule);
    public override int GetHashCode() => _percents.Aggregate(17, (h, p) => h * 31 + p.GetHashCode());
    public override string ToString() => Describe();
}
