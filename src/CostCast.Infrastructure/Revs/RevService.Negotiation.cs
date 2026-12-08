using CostCast.Domain.Costing;
using CostCast.Domain.Formatting;
using CostCast.Domain.Model;
using CostCast.Infrastructure.Projects;
using Microsoft.EntityFrameworkCore;
using DomainTable = CostCast.Domain.Costing.TitleCostTable;

namespace CostCast.Infrastructure.Revs;

public sealed record NegotiationLineDto(int Id, int UnitId, string Unit, string Title, int People, int StartMonth, int Months, decimal WorkRatioPercent);
public sealed record NegotiationOtherDto(int Id, string Name, decimal Price, int PurchaseMonth);

/// <param name="StaleLines">Lines the scenario changes that are no longer in the Rev (ignored when calculating).</param>
/// <param name="Applied">Applied to the Rev, and the Rev still equals it; Name is then the name it had when saved.</param>
public sealed record ScenarioDto(int Id, string Note, DateTimeOffset CreatedAt, string CreatedBy, ScenarioChanges Changes,
    string Name, decimal Offer, decimal PersonMonths, int StaleLines, bool Applied);

public sealed record NegotiationDto(
    int RevNumber, RevStatus Status, uint Version, bool ProjectOpen, bool Editable, bool CanOpenNext,
    decimal Offer, decimal PersonMonths, decimal UsdRate, decimal KurumPayiPercent, decimal TolerancePercent,
    int DurationMonths, DateOnly ProjectStart, DateOnly PriceDate, decimal? TargetOffer,
    List<NegotiationLineDto> Lines, List<NegotiationOtherDto> Others, List<ScenarioDto> Scenarios);

public sealed record ScenarioUnitDto(int UnitId, string Unit, int People, int BasePeople, decimal PersonMonths, decimal Offer);
/// <param name="First">First month the line works ("Oca 27"), null when the scenario removes it.</param>
public sealed record ScenarioRowDto(int Id, int People, string? First, string? Last);
public sealed record ScenarioOtherResultDto(int Id, decimal Offer, string? Month);

public sealed record ScenarioResultDto(
    string Name, int DurationMonths, decimal Offer, decimal Personnel, decimal Other, decimal KurumPayi, decimal Tolerance,
    decimal PersonMonths, int People, List<ScenarioUnitDto> Units, List<ScenarioRowDto> Rows, List<ScenarioOtherResultDto> Others);

/// <param name="Month">"2027-04": the later start month.</param>
public sealed record StartShiftDto(string Month, decimal Difference);
public sealed record SensitivityDto(decimal SalaryRaisePlus1, decimal PriceIncreasePlus5, List<StartShiftDto> LaterStart);

public sealed record SaveScenarioRequest(string? Note, ScenarioChanges Changes);
public sealed record ApplyScenarioRequest(uint Version, ScenarioChanges Changes);
public sealed record TargetRequest(decimal? TargetOffer);

public sealed partial class RevService
{
    // ---------------------------------------------------------------- Varsayımlar ne kadar etkili?

    /// <summary>
    /// How much the offer moves when an assumption is off: every salary raise +1 point, price increase +5 points, and a
    /// later start (1–6 months, same team and duration). Differences between rounded amounts, as shown on screen.
    /// </summary>
    public async Task<SensitivityDto> SensitivityAsync(Actor actor, int projectId, int number, CancellationToken ct = default)
    {
        var (_, rev) = await Load(actor, projectId, number, ct);
        var ctx = await ScenarioContext(rev, ct);
        var a = ctx.Assumptions;
        decimal R(decimal v) => Math.Round(v, MidpointRounding.AwayFromZero);
        var baseOffer = R(ctx.OfferWith(a));
        decimal Diff(CostAssumptions x) => R(ctx.OfferWith(x)) - baseOffer;
        return new SensitivityDto(
            Diff(a with { SalaryRaises = a.SalaryRaises.Plus(1) }), // every raise month 1 point higher
            Diff(a with { PriceIncreasePercent = a.PriceIncreasePercent + 5 }),
            Enumerable.Range(1, 6).Select(k => new StartShiftDto(a.ProjectStart.AddMonths(k).ToString(), Diff(a with { ProjectStart = a.ProjectStart.AddMonths(k) }))).ToList());
    }

    // ---------------------------------------------------------------- Pazarlık (negotiation scenarios)

    public async Task<NegotiationDto> GetNegotiationAsync(Actor actor, int projectId, int number, CancellationToken ct = default)
    {
        var (project, rev) = await Load(actor, projectId, number, ct);
        var ctx = await ScenarioContext(rev, ct);
        var scenarios = await db.Set<Scenario>().AsNoTracking().Where(s => s.RevId == rev.Id).OrderBy(s => s.CreatedAt).ToListAsync(ct);
        await NameOldScenarios(rev, ctx, scenarios, ct);
        var users =await db.Users.AsNoTracking().ToDictionaryAsync(u => u.Id, u => u.DisplayName, ct);
        var latest = project.Revs.Max(r => r.Number);
        var open = project.Status == ProjectStatus.Open;
        var baseResult = ctx.Calculate(ScenarioChanges.None).Cost;

        return new NegotiationDto(rev.Number, rev.Status, rev.Version, open, Editable(project, rev),
            open && rev.Status == RevStatus.Sent && rev.Number == latest,
            baseResult.Offer, baseResult.PersonMonths, rev.Assumptions.UsdRate, rev.Assumptions.KurumPayiPercent, rev.Assumptions.TolerancePercent,
            rev.Assumptions.DurationMonths, rev.Assumptions.ProjectStart, rev.Assumptions.PriceDate, rev.TargetOffer,
            ctx.Lines.Select(l => new NegotiationLineDto(l.Id, l.UnitId, ctx.Units.GetValueOrDefault(l.UnitId, "?"), ctx.Titles.GetValueOrDefault(l.TitleId, "?"),
                l.People, l.StartMonth, l.Months, l.WorkRatioPercent)).ToList(),
            ctx.Others.Select(o => new NegotiationOtherDto(o.Id, o.Label(ctx.Categories), o.Price, o.PurchaseMonth)).ToList(),
            scenarios.Select(s =>
            {
                var r = ctx.Calculate(s.Changes).Cost;
                // Once applied the Rev equals the scenario, so a name made now would say "Rev.0 ile aynı".
                var applied = s.AppliedAt is not null && ctx.IsEmpty(s.Changes);
                return new ScenarioDto(s.Id, s.Note, s.CreatedAt, users.GetValueOrDefault(s.CreatedById, "?"), s.Changes,
                    applied && s.Name is { } saved ? saved : ctx.Describe(s.Changes, rev.Number), r.Offer, r.PersonMonths, ctx.StaleLines(s.Changes), applied);
            }).ToList());
    }

    /// <summary>
    /// Scenarios saved before names were kept (no name, never marked applied) get them once, the first time the list is
    /// read. One the Rev now equals, with a scenario applied to this Rev after it was saved, is taken as the one applied:
    /// it gets that time and the name from the change log ("Rev.0: 20 ay · … · 900.000 $ → 850.000 $").
    /// The others get their name as of now, so this is not done again.
    /// </summary>
    private async Task NameOldScenarios(Rev rev, ScenarioCalc ctx, List<Scenario> scenarios, CancellationToken ct)
    {
        var old = scenarios.Where(s => s.Name is null && s.AppliedAt is null).ToList();
        if (old.Count == 0) return;
        var log = await db.AuditEntries.AsNoTracking().Where(e => e.Action == "rev.scenario" && e.Entity == "Rev" && e.EntityId == rev.Id)
            .OrderBy(e => e.At).ToListAsync(ct);
        foreach (var s in old)
        {
            var entry = ctx.IsEmpty(s.Changes) ? log.FirstOrDefault(e => e.At >= s.CreatedAt) : null;
            s.AppliedAt = entry?.At;
            s.Name = entry is not null ? NameFromLog(entry.Details) ?? ctx.Describe(s.Changes, rev.Number) : ctx.Describe(s.Changes, rev.Number);
            db.Attach(s);
            db.Entry(s).Property(x => x.Name).IsModified = true;
            db.Entry(s).Property(x => x.AppliedAt).IsModified = true;
        }
        await db.SaveChangesAsync(ct);
        foreach (var s in old) db.Entry(s).State = EntityState.Detached;
    }

    /// <summary>
    /// "Rev.0: 20 ay · Yazılım 5 → 4 kişi · 900.000 $ → 850.000 $" → "20 ay · Yazılım 5 → 4 kişi".
    /// Early entries described the Rev after applying ("Rev.0: Rev.0 ile aynı · …"); then the offers are all that is
    /// known: "Teklif 900.000 $ → 850.000 $".
    /// </summary>
    public static string? NameFromLog(string? details)
    {
        if (details is null) return null;
        var colon = details.IndexOf(": ", StringComparison.Ordinal);
        var lastDot = details.LastIndexOf(" · ", StringComparison.Ordinal);
        if (colon < 0 || lastDot <= colon + 2) return null;
        var name = details[(colon + 2)..lastDot].Trim();
        if (name.EndsWith(" ile aynı", StringComparison.Ordinal)) name = "Teklif " + details[(lastDot + 3)..].Trim();
        return name.Length is > 0 and <= 500 ? name : null;
    }

    /// <summary>Calculates a scenario without storing anything (live totals while the PM tries changes).</summary>
    public async Task<ScenarioResultDto> PreviewScenarioAsync(Actor actor, int projectId, int number, ScenarioChanges changes, CancellationToken ct = default)
    {
        var (_, rev) = await Load(actor, projectId, number, ct);
        var ctx = await ScenarioContext(rev, ct);
        var (lines, cost) = ctx.Calculate(Valid(changes));
        var factor = 1m + (rev.Assumptions.KurumPayiPercent + rev.Assumptions.TolerancePercent) / 100m;

        // The engine only sees kept lines; map its results back to the Rev's lines.
        var rowResults = new Dictionary<int, PersonnelRowResult>();
        var k = 0;
        foreach (var r in lines.Rows) if (r.Row is not null) rowResults[r.Id] = cost.Rows[k++];
        var otherResults = new Dictionary<int, OtherCostResult>();
        k = 0;
        foreach (var o in lines.Others) if (o.Item is not null) otherResults[o.Id] = cost.Others[k++];

        var units = ctx.Lines.GroupBy(l => l.UnitId).Select(g => new ScenarioUnitDto(g.Key, ctx.Units.GetValueOrDefault(g.Key, "?"),
            g.Sum(l => rowResults.TryGetValue(l.Id, out var rr) ? rr.Row.People : 0), g.Sum(l => l.People),
            g.Sum(l => rowResults.TryGetValue(l.Id, out var rr) ? rr.PersonMonths : 0),
            g.Sum(l => rowResults.TryGetValue(l.Id, out var rr) ? rr.Cost : 0) * factor)).ToList();

        return new ScenarioResultDto(ctx.Describe(changes, rev.Number), lines.DurationMonths, cost.Offer, cost.Personnel, cost.Other, cost.KurumPayi, cost.Tolerance,
            cost.PersonMonths, cost.People, units,
            ctx.Lines.Select(l => rowResults.TryGetValue(l.Id, out var r)
                ? new ScenarioRowDto(l.Id, r.Row.People, r.FirstMonth?.ShortLabel, r.LastMonth?.ShortLabel)
                : new ScenarioRowDto(l.Id, 0, null, null)).ToList(),
            ctx.Others.Select(o => otherResults.TryGetValue(o.Id, out var r)
                ? new ScenarioOtherResultDto(o.Id, r.Cost * factor, r.PurchaseMonth.ShortLabel)
                : new ScenarioOtherResultDto(o.Id, 0, null)).ToList());
    }

    public async Task<int> SaveScenarioAsync(Actor actor, int projectId, int number, SaveScenarioRequest req, CancellationToken ct = default)
    {
        var (project, rev) = await Load(actor, projectId, number, ct);
        if (project.Status != ProjectStatus.Open) throw new RevException("Proje sonuçlandırılmış.", 409);
        var ctx = await ScenarioContext(rev, ct);
        var changes = Valid(req.Changes);
        ctx.Calculate(changes); // validates
        if (ctx.IsEmpty(changes)) throw new RevException($"Senaryo Rev.{rev.Number} ile aynı; kaydetmek için bir şey değiştirin.");
        var note = (req.Note ?? "").Trim();
        if (note.Length > 500) throw new RevException("Not en fazla 500 karakter olabilir.");
        var s = new Scenario { RevId = rev.Id, Note = note, Changes = ctx.Compact(changes), Name = ctx.Describe(changes, rev.Number), CreatedAt = clock.GetUtcNow(), CreatedById = actor.Id };
        db.Add(s);
        await db.SaveChangesAsync(ct);
        return s.Id;
    }

    public async Task DeleteScenarioAsync(Actor actor, int projectId, int number, int scenarioId, CancellationToken ct = default)
    {
        var (project, rev) = await Load(actor, projectId, number, ct);
        if (project.Status != ProjectStatus.Open) throw new RevException("Proje sonuçlandırılmış.", 409);
        var s = await db.Set<Scenario>().FirstOrDefaultAsync(x => x.Id == scenarioId && x.RevId == rev.Id, ct) ?? throw new RevException("Senaryo bulunamadı.", 404);
        db.Remove(s);
        await db.SaveChangesAsync(ct);
    }

    /// <summary>The client's target. Like notes, it can be set after the Rev is sent (the client answers a sent offer).</summary>
    public async Task SetTargetAsync(Actor actor, int projectId, int number, decimal? target, CancellationToken ct = default)
    {
        var (project, rev) = await Load(actor, projectId, number, ct, track: true);
        if (project.Status != ProjectStatus.Open) throw new RevException("Proje sonuçlandırılmış.", 409);
        if (target is <= 0) throw new RevException("Hedef tutar sıfırdan büyük olmalı.");
        if (target is { } wanted)
        {
            // A target is what the client asks for below our offer; a bigger number is a typing mistake.
            var offer = Math.Round((await ScenarioContext(rev, ct)).Calculate(ScenarioChanges.None).Cost.Offer);
            if (Math.Round(wanted) >= offer)
                throw new RevException($"Hedef, Rev.{rev.Number} teklifinden ({Tr.Usd(offer)}) küçük olmalı.");
        }
        rev.TargetOffer = target is { } t ? Math.Round(t, 0, MidpointRounding.AwayFromZero) : null;
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Applies a scenario to a draft Rev: head counts, line months, prices and the project duration change.</summary>
    public async Task ApplyScenarioAsync(Actor actor, int projectId, int number, ApplyScenarioRequest req, CancellationToken ct = default)
    {
        var (_, rev) = await LoadForEdit(actor, projectId, number, req.Version, ct);
        var ctx = await ScenarioContext(rev, ct);
        var changes = Valid(req.Changes);
        if (ctx.IsEmpty(changes)) throw new RevException($"Senaryo Rev.{rev.Number} ile aynı; uygulanacak bir değişiklik yok.");
        var before = Math.Round(ctx.Calculate(ScenarioChanges.None).Cost.Offer);
        var (lines, cost) = ctx.Calculate(changes);
        // Describe before the lines change: afterwards the Rev already equals the scenario ("ile aynı").
        var description = ctx.Describe(changes, rev.Number);
        // Saved scenarios with these very changes are the one applied: they keep their name and say so.
        var applied = ctx.Compact(changes);
        foreach (var s in await db.Set<Scenario>().Where(s => s.RevId == rev.Id).ToListAsync(ct))
            if (Same(ctx.Compact(s.Changes), applied)) { s.AppliedAt = clock.GetUtcNow(); s.Name ??= description; }
        ApplyLines(rev, lines);
        Touch(rev);
        Audit(actor, "rev.scenario", rev, $"Rev.{rev.Number}: {description} · {Tr.Usd(before)} → {Tr.Usd(cost.Offer)}");
        await Save(ct);
    }

    private static bool Same(ScenarioChanges a, ScenarioChanges b) =>
        a.DurationMonths == b.DurationMonths
        && a.People.Count == b.People.Count && a.People.All(p => b.People.TryGetValue(p.Key, out var n) && n == p.Value)
        && a.Prices.Count == b.Prices.Count && a.Prices.All(p => b.Prices.TryGetValue(p.Key, out var v) && v == p.Value)
        && a.WorkRatios.Count == b.WorkRatios.Count && a.WorkRatios.All(p => b.WorkRatios.TryGetValue(p.Key, out var w) && w == p.Value);

    /// <summary>Writes scenario lines into a Rev (also used when opening the next Rev from a scenario).</summary>
    private void ApplyLines(Rev rev, ScenarioLines lines, Func<PersonnelLine, int>? personnelKey = null, Func<OtherCostLine, int>? otherKey = null)
    {
        personnelKey ??= l => l.Id;
        otherKey ??= o => o.Id;
        var rows = lines.Rows.ToDictionary(r => r.Id);
        var others = lines.Others.ToDictionary(o => o.Id);
        foreach (var l in rev.PersonnelLines.ToList())
        {
            if (!rows.TryGetValue(personnelKey(l), out var r)) continue;
            if (r.Row is null) { rev.PersonnelLines.Remove(l); if (l.Id != 0) db.Remove(l); continue; }
            (l.People, l.StartMonth, l.Months, l.WorkRatioPercent) = (r.Row.People, r.Row.StartMonth, r.Row.Months, r.Row.WorkRatioPercent);
        }
        foreach (var o in rev.OtherCostLines.ToList())
        {
            if (!others.TryGetValue(otherKey(o), out var x)) continue;
            if (x.Item is null) { rev.OtherCostLines.Remove(o); if (o.Id != 0) db.Remove(o); continue; }
            (o.Price, o.PurchaseMonth) = (x.Item.Price, x.Item.PurchaseMonth);
        }
        rev.Assumptions.DurationMonths = lines.DurationMonths;
    }

    private static ScenarioChanges Valid(ScenarioChanges? c) =>
        c is null ? ScenarioChanges.None : new ScenarioChanges(c.DurationMonths, c.People ?? new Dictionary<int, int>(), c.Prices ?? new Dictionary<int, decimal>(), c.WorkRatios);

    private async Task<ScenarioCalc> ScenarioContext(Rev rev, CancellationToken ct)
    {
        var tables = await Tables(ct);
        var pinned = tables.FirstOrDefault(t => t.Id == rev.Assumptions.TitleCostTableId) ?? tables.Last();
        var usable = tables.Where(t => t.EffectiveFrom <= pinned.EffectiveFrom)
            .Select(t => t.ForRev(rev.Assumptions.UsdRate)).ToList();
        var units = await db.Units.AsNoTracking().ToDictionaryAsync(u => u.Id, u => u.Name, ct);
        var titles = await db.Titles.AsNoTracking().ToDictionaryAsync(t => t.Id, t => t.Name, ct);
        var categories = await db.OtherCostCategories.AsNoTracking().ToDictionaryAsync(c => c.Id, c => c.Name, ct);
        return new ScenarioCalc(RevCalculator.ToAssumptions(rev.Assumptions, usable),
            rev.PersonnelLines.OrderBy(l => l.SortOrder).ToList(), rev.OtherCostLines.OrderBy(o => o.SortOrder).ToList(), units, titles, categories);
    }

    /// <summary>A Rev's lines and assumptions, ready to calculate scenarios against.</summary>
    private sealed class ScenarioCalc(CostAssumptions assumptions, List<PersonnelLine> lines, List<OtherCostLine> others, Dictionary<int, string> units, Dictionary<int, string> titles,
        Dictionary<int, string> categories)
    {
        public Dictionary<int, string> Categories => categories;
        public CostAssumptions Assumptions => assumptions;
        public List<PersonnelLine> Lines => lines;

        /// <summary>The Rev's lines priced with other assumptions (Varsayımlar ne kadar etkili?).</summary>
        public decimal OfferWith(CostAssumptions a) => CostEngine.Calculate(a, Rows.Select(r => r.Item2), Items.Select(o => o.Item2)).Offer;
        public List<OtherCostLine> Others => others;
        public Dictionary<int, string> Units => units;
        public Dictionary<int, string> Titles => titles;

        private List<(int, PersonnelRow)> Rows => lines.Select(l => (l.Id, RevCalculator.Row(l, units, assumptions.TitleCostTables))).ToList();
        private List<(int, OtherCost)> Items => others.Select(o => (o.Id, new OtherCost(o.Name, o.Price, o.PurchaseMonth, o.CategoryId))).ToList();

        public (ScenarioLines Lines, CostResult Cost) Calculate(ScenarioChanges changes)
        {
            ScenarioLines l;
            try { l = ScenarioBuilder.Apply(assumptions.DurationMonths, Rows, Items, changes); }
            catch (ArgumentOutOfRangeException ex) { throw new RevException(ex.Message.Split(" (Parameter")[0]); }
            return (l, CostEngine.Calculate(assumptions with { DurationMonths = l.DurationMonths }, l.KeptRows, l.KeptOthers));
        }

        public bool IsEmpty(ScenarioChanges c) => c.IsEmptyFor(assumptions.DurationMonths, Rows, Items);

        /// <summary>Keeps only real changes, so a saved scenario says what it changes and nothing else.</summary>
        public ScenarioChanges Compact(ScenarioChanges c) => new(
            c.DurationMonths is { } d && d != assumptions.DurationMonths ? d : null,
            c.People.Where(p => lines.Any(l => l.Id == p.Key && l.People != p.Value)).ToDictionary(),
            c.Prices.Where(p => others.Any(o => o.Id == p.Key && o.Price != p.Value)).ToDictionary(),
            c.WorkRatios.Where(p => lines.Any(l => l.Id == p.Key && l.WorkRatioPercent != p.Value)).ToDictionary());

        public int StaleLines(ScenarioChanges c) =>
            c.People.Keys.Union(c.WorkRatios.Keys).Count(id => lines.All(l => l.Id != id)) + c.Prices.Keys.Count(id => others.All(o => o.Id != id));

        /// <summary>A short name from the changes: "20 ay · Yazılım 5 → 4 kişi · hizmet alımı 600 bin".</summary>
        public string Describe(ScenarioChanges c, int revNumber)
        {
            var tr = Tr.Culture;
            var parts = new List<string>();
            if (c.DurationMonths is { } d && d != assumptions.DurationMonths) parts.Add($"{d} ay");
            foreach (var g in lines.GroupBy(l => l.UnitId))
            {
                var before = g.Sum(l => l.People);
                var after = g.Sum(l => c.People.TryGetValue(l.Id, out var n) ? n : l.People);
                var name = units.GetValueOrDefault(g.Key, "?");
                if (after == 0) parts.Add($"{name} yok");
                else if (after != before) parts.Add($"{name.Split(' ')[0]} {before} → {after} kişi");
                // A changed work ratio: "Yazılım Uzman Araştırmacı %100 → %50" (lines that stay in the scenario).
                foreach (var l in g)
                    if (c.WorkRatios.TryGetValue(l.Id, out var w) && w != l.WorkRatioPercent && (!c.People.TryGetValue(l.Id, out var np) || np > 0))
                        parts.Add($"{name.Split(' ')[0]} {titles.GetValueOrDefault(l.TitleId, "?")} %{l.WorkRatioPercent.ToString("0.#", tr)} → %{w.ToString("0.#", tr)}");
            }
            foreach (var o in others)
            {
                if (!c.Prices.TryGetValue(o.Id, out var p) || p == o.Price) continue;
                // "Hizmet alımı" reads "hizmet alımı" mid-name; names in capitals ("YARDIM-TEST", "PCB") keep theirs.
                var label = o.Label(categories);
                var name = label.Length > 1 && char.IsUpper(label[0]) && char.IsLower(label[1]) ? char.ToLower(label[0], tr) + label[1..] : label;
                parts.Add(p == 0 ? $"{name} yok"
                    : p % 1000 == 0 ? $"{name} {(p / 1000).ToString("#,0", tr)} bin"
                    : $"{name} {Tr.Usd(p)}");
            }
            if (parts.Count == 0) return $"Rev.{revNumber} ile aynı";
            var text = string.Join(" · ", parts);
            return char.ToUpper(text[0], tr) + text[1..];
        }
    }
}
