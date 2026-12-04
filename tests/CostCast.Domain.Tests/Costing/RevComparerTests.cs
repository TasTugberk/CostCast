using CostCast.Domain.Costing;
using static CostCast.Domain.Tests.Costing.SampleProject;

namespace CostCast.Domain.Tests.Costing;

public class RevComparerTests
{
    // Rev.3 keeps Rev.2's lines 0–6 in place and adds line 7 (saha kabul testi).
    private static readonly LinePair[] RowPairs = [.. Enumerable.Range(0, 7).Select(i => new LinePair(i, i)), new LinePair(null, 7)];
    private static readonly LinePair[] OtherPairs = [.. Enumerable.Range(0, 4).Select(i => new LinePair(i, i))];

    private static CompareInput Rev2(CostAssumptions? a = null) => new(a ?? Assumptions(), Rev2Rows(), Rev2Others());
    private static CompareInput Rev3(CostAssumptions? a = null) => new(a ?? Assumptions(), Rev3Rows(), Rev3Others());

    private static CompareItem Item(RevComparison c, CompareItemKind kind) => c.Items.Single(i => i.Kind == kind);

    [Fact]
    public void Rev2_to_rev3_lists_the_four_changed_lines_and_adds_up_to_810_660()
    {
        var c = RevComparer.Compare(Rev2(), Rev3(), RowPairs, OtherPairs);

        Assert.Equal(810_660m, c.Difference);
        Assert.Equal(c.Difference, c.Items.Sum(i => i.Impact));

        var lines = c.Items.Where(i => i.Kind is CompareItemKind.Personnel or CompareItemKind.Other).ToList();
        Assert.Equal(4, lines.Count);
        Assert.Contains(lines, i => i.Kind == CompareItemKind.Personnel && i.Change == LineChange.Changed && i.AfterIndex == 4);
        Assert.Contains(lines, i => i.Kind == CompareItemKind.Personnel && i.Change == LineChange.Added && i.AfterIndex == 7);
        Assert.Equal(2, lines.Count(i => i.Kind == CompareItemKind.Other && i.Change == LineChange.Changed));
        Assert.All(lines, i => Assert.True(i.Impact != 0));

        // Same assumptions: nothing comes from schedule, rates or shares.
        foreach (var k in new[] { CompareItemKind.Schedule, CompareItemKind.Rates, CompareItemKind.Shares })
        {
            Assert.Equal(LineChange.Unchanged, Item(c, k).Change);
            Assert.Equal(0m, Item(c, k).Impact);
        }
    }

    [Fact]
    public void Removing_a_line_is_the_mirror_of_adding_it()
    {
        var up = RevComparer.Compare(Rev2(), Rev3(), RowPairs, OtherPairs);
        var down = RevComparer.Compare(Rev3(), Rev2(), [.. RowPairs.Select(p => new LinePair(p.AfterIndex, p.BeforeIndex))], OtherPairs);

        Assert.Equal(-810_660m, down.Difference);
        Assert.Equal(down.Difference, down.Items.Sum(i => i.Impact));
        var added = up.Items.Single(i => i.Change == LineChange.Added);
        var removed = down.Items.Single(i => i.Change == LineChange.Removed);
        Assert.Equal(7, removed.BeforeIndex);
        Assert.InRange(added.Impact + removed.Impact, -1m, 1m);
    }

    [Fact]
    public void New_title_costs_show_up_as_one_rates_line_of_842_489()
    {
        var c = RevComparer.Compare(Rev3(), Rev3(Assumptions(null, Tem2026, Oca2027)), [.. Enumerable.Range(0, 8).Select(i => new LinePair(i, i))], OtherPairs);

        Assert.Equal(842_489m, c.Difference);
        Assert.Equal(LineChange.Changed, Item(c, CompareItemKind.Rates).Change);
        Assert.Equal(842_489m, Item(c, CompareItemKind.Rates).Impact);
        Assert.DoesNotContain(c.Items, i => i.Kind is CompareItemKind.Personnel or CompareItemKind.Other);
    }

    [Fact]
    public void Lines_schedule_rates_and_shares_together_add_up_to_the_difference()
    {
        var later = Assumptions(new YearMonth(2027, 4), Tem2026, Oca2027) with { KurumPayiPercent = 8m, SalaryRaises = RaiseSchedule.Of(10m, 1, 7) };
        var c = RevComparer.Compare(Rev2(), Rev3(later), RowPairs, OtherPairs);

        Assert.Equal(c.Difference, c.Items.Sum(i => i.Impact));
        Assert.Equal(LineChange.Changed, Item(c, CompareItemKind.Schedule).Change);
        Assert.True(Item(c, CompareItemKind.Schedule).Impact > 0); // a later start means more raises
        Assert.Equal(LineChange.Changed, Item(c, CompareItemKind.Rates).Change);
        // One more point of kurum payı on the later Rev's cost.
        var shares = Item(c, CompareItemKind.Shares);
        Assert.Equal(LineChange.Changed, shares.Change);
        Assert.InRange(shares.Impact, Math.Round(c.After.Cost * 0.01m) - 2, Math.Round(c.After.Cost * 0.01m) + 2);
    }

    [Fact]
    public void Identical_revs_have_no_difference()
    {
        var c = RevComparer.Compare(Rev3(), Rev3(), [.. Enumerable.Range(0, 8).Select(i => new LinePair(i, i))], OtherPairs);

        Assert.Equal(0m, c.Difference);
        Assert.All(c.Items, i => Assert.Equal(LineChange.Unchanged, i.Change));
        Assert.Equal(3, c.Items.Count);
    }
}
