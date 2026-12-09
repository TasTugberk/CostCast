using CostCast.Domain.Costing;
using CostCast.Domain.Formatting;
using CostCast.Domain.Model;
using CostCast.Infrastructure.Projects;
using Microsoft.EntityFrameworkCore;
using DomainTable = CostCast.Domain.Costing.TitleCostTable;

namespace CostCast.Infrastructure.Revs;

public sealed record RevOptionDto(int Number, RevStatus Status);

public sealed record CompareSideDto(
    int Number, RevStatus Status, DateOnly? SentOn, decimal Offer, decimal UsdRate,
    DateOnly TitleCostTableDate, List<decimal> SalaryRaises, decimal PriceIncreasePercent,
    decimal KurumPayiPercent, decimal TolerancePercent, DateOnly ProjectStart, int DurationMonths, DateOnly PriceDate);

/// <param name="Impact">Effect on the offer in whole USD (kurum payı and tolerans included). All impacts add up to the difference.</param>
public sealed record CompareItemDto(CompareItemKind Kind, LineChange Change, string Name, string Sub, string Before, string After, decimal Impact);

/// <summary>Why a Rev between the two was opened (contract, price-only with reason, specification).</summary>
public sealed record CompareRoundDto(int Number, RevKind Kind, string? Reason, DateOnly? ReceivedOn);

public sealed record CompareArticleDto(int RevNumber, string ArticleNo, string? Title, ContractChangeKind Kind, string? Before, string? After, string? ClientComment, ChangeImpact Impact, string? CostLink);

/// <summary>Our reply in the later Rev compared with the client's file of the same Rev ("Bizim sözleşmemiz").</summary>
public sealed record OurReplyDto(string Note, List<CompareArticleDto> Articles);

public sealed record RevCompareDto(
    int ProjectId, string ProjectName, List<RevOptionDto> Revs, CompareSideDto A, CompareSideDto B,
    decimal Difference, List<CompareItemDto> Items, List<CompareRoundDto> Rounds, List<CompareArticleDto> Articles, OurReplyDto? OurReply);

public sealed partial class RevService
{
    /// <summary>
    /// Rev karşılaştırması: what changed between two Revs, in the contract and in the cost. Only what a PM can
    /// change is listed line by line; title costs and rates come as one line, so the items add up to the difference.
    /// </summary>
    public async Task<RevCompareDto> CompareAsync(Actor actor, int projectId, int? aNumber, int? bNumber, CancellationToken ct = default)
    {
        var project = await Project(actor, projectId, ct);
        var numbers = project.Revs.Select(r => r.Number).OrderBy(n => n).ToList();
        if (numbers.Count < 2) throw new RevException("Karşılaştırmak için en az iki Rev gerekir.", 400);
        var b = bNumber ?? numbers[^1];
        var a = aNumber ?? numbers.LastOrDefault(n => n < b, -1);
        if (!numbers.Contains(a) || !numbers.Contains(b)) throw new RevException("Rev bulunamadı.", 404);
        if (a >= b) throw new RevException("Önceki Rev, sonraki Rev'den önce olmalı.", 400);

        var revs = await db.Revs.AsNoTracking()
            .Include(r => r.PersonnelLines).Include(r => r.OtherCostLines).Include(r => r.ContractChanges)
            .Where(r => r.ProjectId == projectId && r.Number >= a && r.Number <= b)
            .AsSplitQuery().ToListAsync(ct);
        var revA = revs.Single(r => r.Number == a);
        var revB = revs.Single(r => r.Number == b);

        var tables = await Tables(ct);
        var units = await db.Units.AsNoTracking().ToDictionaryAsync(u => u.Id, u => u.Name, ct);
        var titles = await db.Titles.AsNoTracking().ToDictionaryAsync(t => t.Id, t => t.Name, ct);
        var categories = await db.OtherCostCategories.AsNoTracking().ToDictionaryAsync(x => x.Id, x => x.Name, ct);

        var rowsA = revA.PersonnelLines.OrderBy(l => l.SortOrder).ToList();
        var rowsB = revB.PersonnelLines.OrderBy(l => l.SortOrder).ToList();
        var othersA = revA.OtherCostLines.OrderBy(o => o.SortOrder).ToList();
        var othersB = revB.OtherCostLines.OrderBy(o => o.SortOrder).ToList();

        var rowPairs = Pair(rowsA, rowsB, revs.SelectMany(r => r.PersonnelLines).ToDictionary(l => l.Id), revA.Id, l => l.Id, l => l.RevId, l => l.CopiedFromLineId);
        var otherPairs = Pair(othersA, othersB, revs.SelectMany(r => r.OtherCostLines).ToDictionary(o => o.Id), revA.Id, o => o.Id, o => o.RevId, o => o.CopiedFromLineId);

        var (inputA, pinnedA) = Input(revA, rowsA, othersA, tables, units);
        var (inputB, pinnedB) = Input(revB, rowsB, othersB, tables, units);
        var c = RevComparer.Compare(inputA, inputB, rowPairs, otherPairs);

        var items = c.Items.Select(i => i.Kind switch
        {
            CompareItemKind.Personnel => PersonnelItem(i, c, rowsA, rowsB, units, titles),
            CompareItemKind.Other => OtherItem(i, c, othersA, othersB, categories),
            CompareItemKind.Schedule => new CompareItemDto(i.Kind, i.Change, "Proje başlangıcı ve süre", "",
                Schedule(revA.Assumptions), Schedule(revB.Assumptions), i.Impact),
            CompareItemKind.Rates => new CompareItemDto(i.Kind, i.Change,
                pinnedA.Currency == Domain.Model.Currencies.Try || pinnedB.Currency == Domain.Model.Currencies.Try ? "Unvan maliyetleri, artış oranları ve kur" : "Unvan maliyetleri ve artış oranları", "",
                Rates(revA.Assumptions, pinnedA), Rates(revB.Assumptions, pinnedB), i.Impact),
            _ => new CompareItemDto(i.Kind, i.Change, "Kurum payı ve tolerans", "",
                Shares(revA.Assumptions), Shares(revB.Assumptions), i.Impact)
        }).ToList();

        var between = revs.Where(r => r.Number > a).OrderBy(r => r.Number).ToList();
        return new RevCompareDto(project.Id, project.Name,
            project.Revs.OrderBy(r => r.Number).Select(r => new RevOptionDto(r.Number, r.Status)).ToList(),
            Side(revA, c.Before, pinnedA), Side(revB, c.After, pinnedB), c.Difference, items,
            between.Select(r => new CompareRoundDto(r.Number, r.Kind, r.Reason, r.ReceivedOn)).ToList(),
            between.SelectMany(r => r.ContractChanges.OrderBy(x => x.Id).Select(x =>
                new CompareArticleDto(r.Number, x.ArticleNo, x.Title, x.Kind, x.Before, x.After, x.ClientComment, x.Impact, x.CostLink))).ToList(),
            await OurReplyAsync(revB.Id, b, ct));
    }

    /// <summary>What we changed in our reply compared with the client's file of the same Rev; null when either file is missing.</summary>
    private async Task<OurReplyDto?> OurReplyAsync(int revId, int number, CancellationToken ct)
    {
        var docs = await db.Documents.AsNoTracking()
            .Where(d => d.RevId == revId && !d.Replaced && (d.Kind == DocumentKind.ClientContract || d.Kind == DocumentKind.OurContract))
            .Select(d => new { d.Id, d.Kind }).ToListAsync(ct);
        var client = docs.FirstOrDefault(d => d.Kind == DocumentKind.ClientContract);
        var ours = docs.FirstOrDefault(d => d.Kind == DocumentKind.OurContract);
        if (client is null || ours is null) return null;
        var bytes = await db.Set<DocumentContent>().AsNoTracking().Where(c => c.DocumentId == client.Id || c.DocumentId == ours.Id)
            .ToDictionaryAsync(c => c.DocumentId, c => c.Bytes, ct);
        try
        {
            var (before, after) = (Documents.ContractText.Extract(bytes[client.Id]), Documents.ContractText.Extract(bytes[ours.Id]));
            if (before.Count < 2 || after.Count < 2) return new OurReplyDto("Maddeler otomatik bulunamadı; iki dosya karşılaştırılamadı.", []);
            var changes = Documents.ContractComparer.Compare(before, after);
            return new OurReplyDto(changes.Count == 0 ? $"Yanıtımız müşterinin Rev.{number} dosyasıyla aynı." : $"Bizim Rev.{number} yanıtımız, müşterinin Rev.{number} dosyasıyla karşılaştırıldı.",
                changes.Select(x => new CompareArticleDto(number, x.No, x.Title,
                    x.Kind switch { Documents.ArticleChangeKind.Added => ContractChangeKind.Added, Documents.ArticleChangeKind.Removed => ContractChangeKind.Removed, _ => ContractChangeKind.Changed },
                    x.Before, x.After, null, ChangeImpact.NotEvaluated, null)).ToList());
        }
        catch (Exception) { return new OurReplyDto("Dosyalardan biri okunamadı; karşılaştırılamadı.", []); }
    }

    /// <summary>
    /// Pairs each line of the later Rev with the line of the earlier Rev it descends from, following the copy chain
    /// through the Revs in between. Lines without an ancestor are new; earlier lines nobody descends from were removed.
    /// </summary>
    private static List<LinePair> Pair<T>(List<T> before, List<T> after, Dictionary<int, T> all, int beforeRevId,
        Func<T, int> id, Func<T, int> revId, Func<T, int?> copiedFrom)
    {
        var beforeIndex = before.Select((l, i) => (id(l), i)).ToDictionary(x => x.Item1, x => x.i);
        var used = new HashSet<int>();
        var pairs = new List<LinePair>();
        for (var j = 0; j < after.Count; j++)
        {
            var cur = after[j];
            int? ancestor = null;
            while (true)
            {
                if (revId(cur) == beforeRevId) { ancestor = id(cur); break; }
                if (copiedFrom(cur) is not { } from || !all.TryGetValue(from, out var next)) break;
                cur = next;
            }
            if (ancestor is { } anc && beforeIndex.TryGetValue(anc, out var i) && used.Add(i)) pairs.Add(new LinePair(i, j));
            else pairs.Add(new LinePair(null, j));
        }
        for (var i = 0; i < before.Count; i++)
            if (!used.Contains(i)) pairs.Add(new LinePair(i, null));
        return pairs;
    }

    private static (CompareInput, TitleCostTableRef) Input(Rev rev, List<PersonnelLine> rows, List<OtherCostLine> others, List<TitleCostTableRef> tables, Dictionary<int, string> units)
    {
        var pinned = tables.FirstOrDefault(t => t.Id == rev.Assumptions.TitleCostTableId) ?? tables.Last();
        var usable = tables.Where(t => t.EffectiveFrom <= pinned.EffectiveFrom)
            .Select(t => t.ForRev(rev.Assumptions.UsdRate)).ToList();
        return (new CompareInput(RevCalculator.ToAssumptions(rev.Assumptions, usable),
            rows.Select(l => RevCalculator.Row(l, units, usable)).ToList(),
            others.Select(o => new OtherCost(o.Name, o.Price, o.PurchaseMonth, o.CategoryId)).ToList()), pinned);
    }

    private static CompareSideDto Side(Rev r, CostResult cost, TitleCostTableRef pinned)
    {
        var a = r.Assumptions;
        return new CompareSideDto(r.Number, r.Status, r.SentOn, Math.Round(cost.Offer, MidpointRounding.AwayFromZero), a.UsdRate,
            pinned.EffectiveFrom, [.. a.SalaryRaises.Percents], a.PriceIncreasePercent, a.KurumPayiPercent, a.TolerancePercent,
            a.ProjectStart, a.DurationMonths, a.PriceDate);
    }

    private static CompareItemDto PersonnelItem(CompareItem i, RevComparison c, List<PersonnelLine> rowsA, List<PersonnelLine> rowsB,
        Dictionary<int, string> units, Dictionary<int, string> titles)
    {
        var la = i.BeforeIndex is { } x ? rowsA[x] : null;
        var lb = i.AfterIndex is { } y ? rowsB[y] : null;
        string Name(PersonnelLine l) => units.GetValueOrDefault(l.UnitId, "?") + " · " + titles.GetValueOrDefault(l.TitleId, "?");
        var renamed = la is not null && lb is not null && (la.UnitId != lb.UnitId || la.TitleId != lb.TitleId);
        string Text(PersonnelLine? l, PersonnelRowResult? r)
        {
            if (l is null || r is null) return "—";
            var period = r.FirstMonth is { } f && r.LastMonth is { } e
                ? $"{f.ShortLabel} – {e.ShortLabel} ({e.Index - f.Index + 1} ay)"
                : "proje süresi dışında";
            return (renamed ? Name(l) + " · " : "") + $"{l.People} kişi · {period} · {Tr.Percent(l.WorkRatioPercent)}";
        }
        return new CompareItemDto(i.Kind, i.Change, Name(lb ?? la!),
            i.Change switch { LineChange.Added => "Yeni satır", LineChange.Removed => "Silinen satır", _ => "Satır değişti" },
            Text(la, i.BeforeIndex is { } bi ? c.Before.Rows[bi] : null), Text(lb, i.AfterIndex is { } ai ? c.After.Rows[ai] : null), i.Impact);
    }

    private static CompareItemDto OtherItem(CompareItem i, RevComparison c, List<OtherCostLine> othersA, List<OtherCostLine> othersB, Dictionary<int, string> categories)
    {
        var oa = i.BeforeIndex is { } x ? othersA[x] : null;
        var ob = i.AfterIndex is { } y ? othersB[y] : null;
        var renamed = oa is not null && ob is not null && oa.Label(categories) != ob.Label(categories);
        string Text(OtherCostLine? o, OtherCostResult? r) =>
            o is null || r is null ? "—" : (renamed ? o.Label(categories) + " · " : "") + $"{Tr.Usd(o.Price)} · {r.PurchaseMonth.ShortLabel}";
        return new CompareItemDto(i.Kind, i.Change, (ob ?? oa!).Label(categories),
            i.Change switch { LineChange.Added => "Yeni gider", LineChange.Removed => "Silinen gider", _ => "Gider değişti" },
            Text(oa, i.BeforeIndex is { } bi ? c.Before.Others[bi] : null), Text(ob, i.AfterIndex is { } ai ? c.After.Others[ai] : null), i.Impact);
    }

    private static string Schedule(RevAssumptions a) =>
        $"Başlangıç {RevCalculator.ToMonth(a.ProjectStart).ShortLabel} · {a.DurationMonths} ay · fiyatlar {RevCalculator.ToMonth(a.PriceDate).ShortLabel}";

    // A TL table is converted at the Rev's rate, so the rate is part of what changed personnel cost.
    private static string Rates(RevAssumptions a, TitleCostTableRef pinned) =>
        $"{pinned.EffectiveFrom.ToString("d MMM yyyy", Tr.Culture)} unvan maliyetleri · maaş artışı {a.SalaryRaises.Describe()} · fiyat artışı {Tr.Percent(a.PriceIncreasePercent)}"
        + (pinned.Currency == Domain.Model.Currencies.Try ? $" · kur {a.UsdRate.ToString("N2", Tr.Culture)} ₺" : "");

    private static string Shares(RevAssumptions a) => $"{Tr.Percent(a.KurumPayiPercent)} · {Tr.Percent(a.TolerancePercent)}";
}
