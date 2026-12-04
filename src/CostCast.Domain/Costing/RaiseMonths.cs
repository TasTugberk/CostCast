namespace CostCast.Domain.Costing;

/// <summary>
/// The calendar months salaries are raised in, stored as a 12-bit mask (bit 0 = Ocak … bit 11 = Aralık).
/// The default is Ocak and Temmuz, as before months could be chosen.
/// </summary>
public static class RaiseMonths
{
    public const int Default = (1 << 0) | (1 << 6);
    public const int All = (1 << 12) - 1;

    private static readonly string[] Names = ["Ocak", "Şubat", "Mart", "Nisan", "Mayıs", "Haziran", "Temmuz", "Ağustos", "Eylül", "Ekim", "Kasım", "Aralık"];

    public static bool Contains(int mask, int month) => (mask & (1 << (month - 1))) != 0;

    /// <summary>Months 1–12, in calendar order.</summary>
    public static List<int> ToList(int mask) => Enumerable.Range(1, 12).Where(m => Contains(mask, m)).ToList();

    /// <summary>The mask for months 1–12; null when the list is empty or has a month outside 1–12.</summary>
    public static int? FromList(IEnumerable<int>? months)
    {
        if (months is null) return null;
        var mask = 0;
        foreach (var m in months)
        {
            if (m is < 1 or > 12) return null;
            mask |= 1 << (m - 1);
        }
        return mask == 0 ? null : mask;
    }

    /// <summary>"Ocak ve Temmuz", "Ocak, Nisan ve Ekim", "her ay".</summary>
    public static string Describe(int mask)
    {
        if ((mask & All) == All) return "her ay";
        var names = ToList(mask).Select(m => Names[m - 1]).ToList();
        return names.Count switch
        {
            0 => "hiçbir ay",
            1 => names[0],
            _ => string.Join(", ", names[..^1]) + " ve " + names[^1],
        };
    }
}
