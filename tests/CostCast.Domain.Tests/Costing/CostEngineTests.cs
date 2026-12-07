using CostCast.Domain.Costing;
using CostCast.Domain.Formatting;
using static CostCast.Domain.Tests.Costing.SampleProject;

namespace CostCast.Domain.Tests.Costing;

/// <summary>Golden numbers from the design prototype. If one of these changes, the app no longer matches design/.</summary>
public class CostEngineTests
{
    private static long R(decimal v) => (long)Math.Round(v, MidpointRounding.AwayFromZero);

    [Fact]
    public void Rev3_matches_the_design()
    {
        var r = CostEngine.Calculate(Assumptions(), Rev3Rows(), Rev3Others());

        Assert.Equal(25_781_096, R(r.Personnel));
        Assert.Equal(4_448_302, R(r.Other));
        Assert.Equal(30_229_398, R(r.Cost));
        Assert.Equal(2_116_058, R(r.KurumPayi));
        Assert.Equal(4_534_410, R(r.Tolerance));
        Assert.Equal(36_879_866, R(r.Offer));
        Assert.Equal("36.879.866 ₺", Tr.Tl(r.Offer));
        Assert.Equal(160m, r.PersonMonths);
        Assert.Equal(10, r.People);
    }

    [Fact]
    public void Rev3_units_match_the_design()
    {
        var r = CostEngine.Calculate(Assumptions(), Rev3Rows(), Rev3Others());
        var units = r.Units.ToDictionary(u => u.Unit);

        Assert.Equal(16_707_198, R(units[Yazilim].Cost));
        Assert.Equal(5_373_599, R(units[Elektronik].Cost));
        Assert.Equal(3_700_299, R(units[Test].Cost));
        Assert.Equal(108m, units[Yazilim].PersonMonths);
        Assert.Equal(30m, units[Elektronik].PersonMonths);
        Assert.Equal(22m, units[Test].PersonMonths);
    }

    [Fact]
    public void Rev2_matches_the_design_and_rev3_is_810_660_more()
    {
        var rev2 = CostEngine.Calculate(Assumptions(), Rev2Rows(), Rev2Others());
        var rev3 = CostEngine.Calculate(Assumptions(), Rev3Rows(), Rev3Others());

        Assert.Equal(36_069_206, R(rev2.Offer));
        // Differences are taken between the rounded amounts shown on screen, so they always add up:
        // 36.879.866 − 36.069.206 = 810.660. (The prototype showed 810.659, the rounded raw difference.)
        Assert.Equal(810_660, R(rev3.Offer) - R(rev2.Offer));
    }

    [Fact]
    public void New_title_costs_from_january_2027_add_842_489()
    {
        var oldCosts = CostEngine.Calculate(Assumptions(), Rev3Rows(), Rev3Others());
        var newCosts = CostEngine.Calculate(Assumptions(null, Tem2026, Oca2027), Rev3Rows(), Rev3Others());

        Assert.Equal(37_722_355, R(newCosts.Offer));
        Assert.Equal(842_489, R(newCosts.Offer - oldCosts.Offer));
    }

    [Fact]
    public void Starting_in_april_instead_of_january_costs_2_263_328_more()
    {
        var jan = CostEngine.Calculate(Assumptions(), Rev3Rows(), Rev3Others());
        var apr = CostEngine.Calculate(Assumptions(new YearMonth(2027, 4)), Rev3Rows(), Rev3Others());

        Assert.Equal(2_263_328, R(apr.Offer - jan.Offer));
    }

    [Fact]
    public void Monthly_series_adds_up_to_the_totals()
    {
        var r = CostEngine.Calculate(Assumptions(), Rev3Rows(), Rev3Others());

        Assert.Equal(24, r.Months.Count);
        Assert.Equal(new YearMonth(2027, 1), r.Months[0].Month);
        Assert.Equal(R(r.Personnel), R(r.Months.Sum(m => m.Personnel)));
        Assert.Equal(R(r.Other), R(r.Months.Sum(m => m.Other)));
    }

    [Fact]
    public void Salary_raises_fall_on_calendar_january_and_july_by_default()
    {
        var table = new YearMonth(2026, 7);
        var d = RaiseSchedule.Default;
        Assert.Equal(1m, d.FactorBetween(table, new YearMonth(2026, 12)));
        Assert.Equal(1.12m, d.FactorBetween(table, new YearMonth(2027, 1)));
        Assert.Equal(1.12m, d.FactorBetween(table, new YearMonth(2027, 6)));
        Assert.Equal(1.12m * 1.12m, d.FactorBetween(table, new YearMonth(2027, 7)));
        // A table dated 1 January replaces that January's raise.
        Assert.Equal(1m, d.FactorBetween(new YearMonth(2027, 1), new YearMonth(2027, 6)));
    }

    [Fact]
    public void Each_month_has_its_own_raise()
    {
        var s = new RaiseSchedule([10m, 0, 0, 0, 0, 0, 8m, 0, 0, 0, 0, 0]); // Ocak %10, Temmuz %8
        var table = new YearMonth(2026, 7);
        Assert.Equal(1.10m, s.FactorBetween(table, new YearMonth(2027, 6)));
        Assert.Equal(1.10m * 1.08m, s.FactorBetween(table, new YearMonth(2027, 7)));
        Assert.Equal(1.10m * 1.08m * 1.10m, s.FactorBetween(table, new YearMonth(2028, 1)));
        Assert.Equal(18.8m, s.YearlyPercent);
        Assert.Equal(1m, RaiseSchedule.None.FactorBetween(table, new YearMonth(2030, 1)));

        // The whole calculation follows: a lower July raise costs less than %12 twice, and no raise at all least.
        var a = Assumptions();
        var standard = CostEngine.Calculate(a, Rev3Rows(), []).Personnel;
        var lowerJuly = CostEngine.Calculate(a with { SalaryRaises = new RaiseSchedule([12m, 0, 0, 0, 0, 0, 5m, 0, 0, 0, 0, 0]) }, Rev3Rows(), []).Personnel;
        var none = CostEngine.Calculate(a with { SalaryRaises = RaiseSchedule.None }, Rev3Rows(), []).Personnel;
        Assert.True(lowerJuly < standard);
        Assert.True(none < lowerJuly);
        // The usual schedule written month by month is the same as the default.
        Assert.Equal(standard, CostEngine.Calculate(a with { SalaryRaises = RaiseSchedule.Of(12m, 1, 7) }, Rev3Rows(), []).Personnel);
    }

    [Fact]
    public void Raise_schedules_are_checked_described_and_stored()
    {
        var s = new RaiseSchedule([10m, 0, 0, 0, 0, 0, 8.5m, 0, 0, 0, 0, 0]);
        Assert.Equal("Ocak %10, Temmuz %8,5", s.Describe());
        Assert.Equal("artış yok", RaiseSchedule.None.Describe());
        Assert.Equal("10;0;0;0;0;0;8.5;0;0;0;0;0", s.Serialize());
        Assert.Equal(s, RaiseSchedule.Parse(s.Serialize()));
        Assert.Equal(new RaiseSchedule([11m, 0, 0, 0, 0, 0, 9.5m, 0, 0, 0, 0, 0]), s.Plus(1)); // months without a raise stay 0

        Assert.True(RaiseSchedule.TryCreate([.. s.Percents], out var ok, out _));
        Assert.Equal(s, ok);
        Assert.False(RaiseSchedule.TryCreate([1m, 2m], out _, out var count));
        Assert.Equal("Maaş artışı için 12 ayın oranı gönderilmeli.", count);
        Assert.False(RaiseSchedule.TryCreate([0, 150m, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0], out _, out var range));
        Assert.Equal("Şubat: maaş artışı %0 ile %100 arasında olmalı.", range);
    }

    [Fact]
    public void A_project_starting_in_april_gets_its_first_raise_in_july()
    {
        var tables = new[] { Tem2026 };
        var apr = CostEngine.MonthlyTitleCost(tables, Uzman, new YearMonth(2027, 4), RaiseSchedule.Default);
        var jun = CostEngine.MonthlyTitleCost(tables, Uzman, new YearMonth(2027, 6), RaiseSchedule.Default);
        var jul = CostEngine.MonthlyTitleCost(tables, Uzman, new YearMonth(2027, 7), RaiseSchedule.Default);

        Assert.Equal(118_000m * 1.12m, apr);
        Assert.Equal(apr, jun);
        Assert.Equal(118_000m * 1.12m * 1.12m, jul);
    }
    [Fact]
    public void Months_past_the_project_end_are_not_counted()
    {
        var rows = new List<PersonnelRow> { new(Test, Uzman, 1, 20, 10) };
        var r = CostEngine.Calculate(Assumptions(), rows, []);

        Assert.Equal(4m, r.PersonMonths);
        Assert.True(r.Rows[0].RunsPastProjectEnd);
        Assert.Equal(new YearMonth(2028, 12), r.Rows[0].LastMonth);
    }

    [Fact]
    public void Amounts_are_in_usd_and_the_tl_equivalent_uses_the_entered_rate()
    {
        Assert.Equal("857.671 $", Tr.Usd(857_671.3m));
        Assert.Equal("≈ 36.879.853 ₺", Tr.TlOf(857_671m, 43m));
        Assert.Equal("%7", Tr.Percent(7m));
        Assert.Equal("%12,5", Tr.Percent(12.5m));
    }
}
