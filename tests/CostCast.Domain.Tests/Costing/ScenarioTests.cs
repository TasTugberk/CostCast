using CostCast.Domain.Costing;
using static CostCast.Domain.Tests.Costing.SampleProject;

namespace CostCast.Domain.Tests.Costing;

public class ScenarioTests
{
    private static readonly List<(int Id, PersonnelRow Row)> Rows = [.. Rev3Rows().Select((r, i) => (100 + i, r))];
    private static readonly List<(int Id, OtherCost Item)> Others = [.. Rev3Others().Select((o, i) => (200 + i, o))];
    private static decimal Offer(ScenarioLines l) => CostEngine.Calculate(Assumptions() with { DurationMonths = l.DurationMonths }, l.KeptRows, l.KeptOthers).Offer;

    [Fact]
    public void No_changes_gives_the_rev_offer()
    {
        var l = ScenarioBuilder.Apply(24, Rows, Others, ScenarioChanges.None);
        Assert.Equal(36_879_866m, Math.Round(Offer(l)));
        Assert.True(ScenarioChanges.None.IsEmptyFor(24, Rows, Others));
    }

    [Fact]
    public void Zero_removes_a_line_and_other_counts_replace_people()
    {
        var ch = new ScenarioChanges(null, new Dictionary<int, int> { [107] = 0, [102] = 1 }, new Dictionary<int, decimal> { [203] = 600_000m, [202] = 0 });
        var l = ScenarioBuilder.Apply(24, Rows, Others, ch);

        Assert.Null(l.Rows.Single(r => r.Id == 107).Row);
        Assert.Equal(1, l.Rows.Single(r => r.Id == 102).Row!.People);
        Assert.Null(l.Others.Single(o => o.Id == 202).Item);
        Assert.Equal(600_000m, l.Others.Single(o => o.Id == 203).Item!.Price);
        Assert.Equal(7, l.KeptRows.Count());
        Assert.True(Offer(l) < 36_879_866m);
        Assert.False(ch.IsEmptyFor(24, Rows, Others));
    }

    [Fact]
    public void A_shorter_project_moves_and_shortens_every_line_in_proportion()
    {
        var l = ScenarioBuilder.Apply(24, Rows, Others, new ScenarioChanges(20, new Dictionary<int, int>(), new Dictionary<int, decimal>()));

        Assert.Equal(20, l.DurationMonths);
        Assert.Equal((0, 20), (l.Rows[0].Row!.StartMonth, l.Rows[0].Row!.Months));   // 0, 24 → 0, 20
        Assert.Equal((10, 10), (l.Rows[5].Row!.StartMonth, l.Rows[5].Row!.Months));  // 12, 12 → 10, 10
        Assert.Equal((17, 3), (l.Rows[7].Row!.StartMonth, l.Rows[7].Row!.Months));   // 20, 4 → 16.7, 3.3
        Assert.Equal(18, l.Others[2].Item!.PurchaseMonth);                            // 21 → 17.5
        // Same team in less time: less person-months, so a lower offer.
        var r = CostEngine.Calculate(Assumptions() with { DurationMonths = 20 }, l.KeptRows, l.KeptOthers);
        Assert.True(r.PersonMonths < 160m);
        Assert.True(r.Offer < 36_879_866m);
    }

    [Fact]
    public void Lines_stay_inside_a_much_shorter_project()
    {
        var l = ScenarioBuilder.Apply(24, Rows, Others, new ScenarioChanges(2, new Dictionary<int, int>(), new Dictionary<int, decimal>()));
        Assert.All(l.KeptRows, r => Assert.InRange(r.StartMonth, 0, 1));
        Assert.All(l.KeptRows, r => Assert.True(r.Months >= 1));
        Assert.All(l.KeptOthers, o => Assert.InRange(o.PurchaseMonth, 0, 1));
    }

    [Fact]
    public void Invalid_values_are_refused()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => ScenarioBuilder.Apply(24, Rows, Others, new ScenarioChanges(0, new Dictionary<int, int>(), new Dictionary<int, decimal>())));
        Assert.Throws<ArgumentOutOfRangeException>(() => ScenarioBuilder.Apply(24, Rows, Others, new ScenarioChanges(null, new Dictionary<int, int> { [100] = -1 }, new Dictionary<int, decimal>())));
        Assert.Throws<ArgumentOutOfRangeException>(() => ScenarioBuilder.Apply(24, Rows, Others, new ScenarioChanges(null, new Dictionary<int, int>(), new Dictionary<int, decimal> { [200] = -5 })));
        Assert.Throws<ArgumentOutOfRangeException>(() => ScenarioBuilder.Apply(24, Rows, Others, new ScenarioChanges(null, new Dictionary<int, int>(), new Dictionary<int, decimal>(), new Dictionary<int, decimal> { [100] = 0 })));
        Assert.Throws<ArgumentOutOfRangeException>(() => ScenarioBuilder.Apply(24, Rows, Others, new ScenarioChanges(null, new Dictionary<int, int>(), new Dictionary<int, decimal>(), new Dictionary<int, decimal> { [100] = 120 })));
    }

    [Fact]
    public void A_work_ratio_scales_the_line_and_its_person_months()
    {
        // Line 100 at half time: its cost and person-months are halved, nothing else changes.
        var half = Rows[0].Row.WorkRatioPercent / 2;
        var ch = new ScenarioChanges(null, new Dictionary<int, int>(), new Dictionary<int, decimal>(), new Dictionary<int, decimal> { [100] = half });
        var l = ScenarioBuilder.Apply(24, Rows, Others, ch);
        Assert.Equal(half, l.Rows[0].Row!.WorkRatioPercent);
        var a = Assumptions();
        var before = CostEngine.Calculate(a, Rows.Select(r => r.Row), Others.Select(o => o.Item));
        var after = CostEngine.Calculate(a, l.KeptRows, l.KeptOthers);
        Assert.Equal(before.Rows[0].PersonMonths / 2, after.Rows[0].PersonMonths);
        Assert.Equal(Math.Round(before.Rows[0].Cost / 2, 2), Math.Round(after.Rows[0].Cost, 2));
        Assert.Equal(before.Rows[1].Cost, after.Rows[1].Cost);
        Assert.False(ch.IsEmptyFor(24, Rows, Others));
        // The same ratio as the Rev is no change; scenarios saved before ratios existed have none.
        Assert.True(new ScenarioChanges(null, new Dictionary<int, int>(), new Dictionary<int, decimal>(), new Dictionary<int, decimal> { [100] = Rows[0].Row.WorkRatioPercent }).IsEmptyFor(24, Rows, Others));
        Assert.Empty(new ScenarioChanges(null, new Dictionary<int, int>(), new Dictionary<int, decimal>()).WorkRatios);
    }
}
