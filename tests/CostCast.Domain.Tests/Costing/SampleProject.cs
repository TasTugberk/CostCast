using CostCast.Domain.Costing;

namespace CostCast.Domain.Tests.Costing;

/// <summary>"Akıllı Sensör Platformu" from design/: the numbers every screen of the prototype shows.</summary>
internal static class SampleProject
{
    public const int Arastirmaci = 1, Uzman = 2, KidemliUzman = 3, Basuzman = 4, KidemliBasuzman = 5;

    public static readonly TitleCostTable Tem2026 = new(new YearMonth(2026, 7), new Dictionary<int, decimal>
    {
        [Arastirmaci] = 95_000m, [Uzman] = 118_000m, [KidemliUzman] = 142_000m, [Basuzman] = 168_000m, [KidemliBasuzman] = 196_000m
    });

    /// <summary>The table saved on 2 Ara 2026: every title +%15 from 1 Ocak 2027.</summary>
    public static readonly TitleCostTable Oca2027 = new(new YearMonth(2027, 1),
        Tem2026.MonthlyCost.ToDictionary(kv => kv.Key, kv => kv.Value * 1.15m));

    public static CostAssumptions Assumptions(YearMonth? start = null, params TitleCostTable[] tables) => new(
        ProjectStart: start ?? new YearMonth(2027, 1),
        DurationMonths: 24,
        PriceDate: new YearMonth(2026, 12),
        SalaryRaises: RaiseSchedule.Default, // %12 in Ocak and Temmuz
        PriceIncreasePercent: 30m,
        KurumPayiPercent: 7m,
        TolerancePercent: 15m,
        TitleCostTables: tables.Length > 0 ? tables : [Tem2026]);

    public const string Yazilim = "Yazılım Geliştirme", Elektronik = "Elektronik Tasarım", Test = "Test ve Doğrulama";

    public static List<PersonnelRow> Rev3Rows() =>
    [
        new(Yazilim, KidemliUzman, 1, 0, 24),
        new(Yazilim, Uzman, 2, 0, 24),
        new(Yazilim, Arastirmaci, 2, 3, 18),
        new(Elektronik, Basuzman, 1, 0, 24, 50m),
        new(Elektronik, Uzman, 1, 0, 18),
        new(Test, Uzman, 1, 12, 12),
        new(Test, Arastirmaci, 1, 12, 12, 50m),
        new(Test, Uzman, 1, 20, 4) // saha kabul testi (Madde 9.3)
    ];

    public static List<OtherCost> Rev3Others() =>
    [
        new("Makine ve teçhizat", 1_850_000m, 3),
        new("Sarf malzemesi", 640_000m, 9),
        new("Seyahat", 220_000m, 21),
        new("Hizmet alımı", 900_000m, 15)
    ];

    /// <summary>Rev.2: Elektronik Uzman 20 months, no saha testi, cheaper machine and travel.</summary>
    public static List<PersonnelRow> Rev2Rows()
    {
        var rows = Rev3Rows();
        rows.RemoveAt(7);
        rows[4] = rows[4] with { Months = 20 };
        return rows;
    }

    public static List<OtherCost> Rev2Others()
    {
        var o = Rev3Others();
        o[0] = o[0] with { Price = 1_700_000m };
        o[2] = o[2] with { Price = 140_000m };
        return o;
    }
}
