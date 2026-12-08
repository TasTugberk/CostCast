using System.Text;
using CostCast.Domain.Model;
using CostCast.Infrastructure.Audit;
using CostCast.Infrastructure.Data;
using CostCast.Infrastructure.Projects;
using Microsoft.EntityFrameworkCore;

namespace CostCast.Infrastructure.Reports;

public sealed record ReportKpis(
    int SentCount, decimal SentValue, int NewProjects,
    int WonCount, decimal WonValue, int LostCount, decimal LostValue, int CancelledCount,
    decimal? WinRate, decimal? AvgChangePercent, decimal? AvgRounds);

public sealed record ReportMonth(string Month, int SentCount, decimal SentValue, int WonCount, decimal WonValue, int LostCount);

public sealed record ReportReason(string Reason, int Count);

public sealed record ReportProject(int Id, string Name, string Client, string Pms, string Status, int Revs, int SentRevs,
    decimal FirstOffer, decimal LastOffer, decimal? ChangePercent, DateOnly CreatedOn, DateOnly? ClosedOn, string? Reason);

public sealed record ReportPm(int Id, string Name, int SentCount, decimal SentValue, int WonCount, decimal WonValue, int LostCount);

public sealed record Report(DateOnly From, DateOnly To, bool SeesAll, ReportKpis Kpis, List<ReportMonth> Months,
    List<ReportReason> Reasons, List<ReportProject> Projects, List<ReportPm> Pms);

public sealed class ReportException(string message) : Exception(message);

/// <summary>
/// Raporlar: offers and outcomes over a period. A PM sees their own projects; team leaders and admins see all.
/// Amounts are offer amounts (USD, rounded as on screen). A project's value is its last sent offer.
/// </summary>
public sealed class ReportService(CostCastDbContext db, RevCalculator calc, TimeProvider clock)
{
    public async Task<Report> GetAsync(Actor actor, DateOnly from, DateOnly to, CancellationToken ct = default)
    {
        if (to < from) throw new ReportException("Bitiş tarihi başlangıçtan önce olamaz.");
        if (to.DayNumber - from.DayNumber > 5 * 366) throw new ReportException("Rapor en fazla 5 yıllık olabilir.");

        var q = db.Projects.AsNoTracking().Include(p => p.Members).Include(p => p.Revs).AsQueryable();
        if (!actor.SeesAll) q = q.Where(p => p.Members.Any(m => m.UserId == actor.Id));
        var projects = await q.ToListAsync(ct);
        var costs = await calc.CalculateAsync(projects.SelectMany(p => p.Revs).Select(r => r.Id).ToList(), ct);
        var users = await db.Users.AsNoTracking().ToDictionaryAsync(u => u.Id, u => u.DisplayName, ct);
        var offset = clock.GetLocalNow().Offset;
        DateOnly Local(DateTimeOffset t) => DateOnly.FromDateTime(t.ToOffset(offset).DateTime);
        decimal Offer(Rev r) => costs.TryGetValue(r.Id, out var c) ? Math.Round(c.Offer, MidpointRounding.AwayFromZero) : 0;
        bool In(DateOnly d) => d >= from && d <= to;

        // Per project: sent Revs in order, the value used for outcomes, first and last offer.
        var facts = projects.Select(p =>
        {
            var revs = p.Revs.OrderBy(r => r.Number).ToList();
            var sent = revs.Where(r => r.Status == RevStatus.Sent && r.SentOn is not null).ToList();
            var first = sent.FirstOrDefault() ?? revs.First();
            var last = sent.LastOrDefault() ?? revs.Last();
            var closed = p.ClosedAt is { } c ? Local(c) : (DateOnly?)null;
            return new { P = p, Revs = revs, Sent = sent, First = Offer(first), Last = Offer(last), Closed = closed };
        }).ToList();

        var sentInPeriod = facts.SelectMany(f => f.Sent.Where(r => In(r.SentOn!.Value)).Select(r => new { f.P, Rev = r, Value = Offer(r) })).ToList();
        var closedInPeriod = facts.Where(f => f.Closed is { } d && In(d)).ToList();
        var won = closedInPeriod.Where(f => f.P.Status == ProjectStatus.Won).ToList();
        var lost = closedInPeriod.Where(f => f.P.Status == ProjectStatus.Lost).ToList();
        var cancelled = closedInPeriod.Where(f => f.P.Status == ProjectStatus.Cancelled).ToList();
        var changes = won.Where(f => f.First > 0 && f.Sent.Count > 1).Select(f => (f.Last - f.First) / f.First * 100).ToList();

        var kpis = new ReportKpis(
            sentInPeriod.Count, sentInPeriod.Sum(s => s.Value),
            facts.Count(f => In(Local(f.P.CreatedAt))),
            won.Count, won.Sum(f => f.Last), lost.Count, lost.Sum(f => f.Last), cancelled.Count,
            won.Count + lost.Count > 0 ? Math.Round((decimal)won.Count / (won.Count + lost.Count) * 100, 1) : null,
            changes.Count > 0 ? Math.Round(changes.Average(), 1) : null,
            won.Count > 0 ? Math.Round((decimal)won.Average(f => f.Sent.Count), 1) : null);

        var months = new List<ReportMonth>();
        for (var m = new DateOnly(from.Year, from.Month, 1); m <= to; m = m.AddMonths(1))
        {
            bool InMonth(DateOnly d) => d.Year == m.Year && d.Month == m.Month && In(d);
            var s = sentInPeriod.Where(x => InMonth(x.Rev.SentOn!.Value)).ToList();
            var w = won.Where(f => InMonth(f.Closed!.Value)).ToList();
            months.Add(new ReportMonth($"{m:yyyy-MM}", s.Count, s.Sum(x => x.Value), w.Count, w.Sum(f => f.Last),
                lost.Concat(cancelled).Count(f => InMonth(f.Closed!.Value))));
        }

        var reasons = lost.Concat(cancelled)
            .GroupBy(f => string.IsNullOrWhiteSpace(f.P.OutcomeReason) ? "Belirtilmedi" : f.P.OutcomeReason!)
            .Select(g => new ReportReason(g.Key, g.Count())).OrderByDescending(r => r.Count).ThenBy(r => r.Reason).ToList();

        // Projects with something in the period: open at some point in it, or created / closed in it.
        var rows = facts.Where(f => Local(f.P.CreatedAt) <= to && (f.Closed is null || f.Closed >= from))
            .OrderByDescending(f => f.Closed ?? DateOnly.MaxValue).ThenBy(f => f.P.Name)
            .Select(f => new ReportProject(f.P.Id, f.P.Name, f.P.Client,
                string.Join(", ", f.P.Members.Select(m => users.GetValueOrDefault(m.UserId, "?"))),
                f.P.Status switch
                {
                    ProjectStatus.Won => "Kabul edildi", ProjectStatus.Lost => "Kaybedildi", ProjectStatus.Cancelled => "İptal edildi",
                    _ => f.Revs.Last().Status == RevStatus.Sent ? "Müşteride" : "Sıra bizde"
                },
                f.Revs.Count, f.Sent.Count, f.First, f.Last,
                f.First > 0 && f.Sent.Count > 1 ? Math.Round((f.Last - f.First) / f.First * 100, 1) : null,
                Local(f.P.CreatedAt), f.Closed, f.P.OutcomeReason))
            .ToList();

        var pms = actor.SeesAll
            ? projects.SelectMany(p => p.Members.Select(m => m.UserId)).Distinct().Select(id =>
            {
                bool Mine(Project p) => p.Members.Any(m => m.UserId == id);
                var s = sentInPeriod.Where(x => Mine(x.P)).ToList();
                var w = won.Where(f => Mine(f.P)).ToList();
                return new ReportPm(id, users.GetValueOrDefault(id, "?"), s.Count, s.Sum(x => x.Value), w.Count, w.Sum(f => f.Last), lost.Count(f => Mine(f.P)));
            }).OrderByDescending(p => p.SentValue).ThenBy(p => p.Name).ToList()
            : [];

        return new Report(from, to, actor.SeesAll, kpis, months, reasons, rows, pms);
    }

    /// <summary>The filters of the Projeler table (Raporlar), so the CSV has the rows the screen shows.</summary>
    /// <param name="Query">Part of the project or client name, any case.</param>
    /// <param name="Status">"Sıra bizde", "Müşteride", "Kabul edildi", "Kaybedildi" or "İptal edildi".</param>
    /// <param name="Pm">A project manager's name as the table shows it.</param>
    public sealed record ProjectFilter(string? Query = null, string? Status = null, string? Pm = null)
    {
        public bool Matches(ReportProject p)
        {
            var tr = Domain.Formatting.Tr.Culture;
            var q = Query?.Trim();
            return (string.IsNullOrEmpty(q) || (p.Name + " " + p.Client).ToLower(tr).Contains(q.ToLower(tr)))
                && (string.IsNullOrEmpty(Status) || p.Status == Status)
                && (string.IsNullOrEmpty(Pm) || p.Pms.Split(", ").Contains(Pm));
        }
    }

    /// <summary>The report's project table as CSV for Excel (only the rows the filter keeps).</summary>
    public async Task<byte[]> ProjectsCsvAsync(Actor actor, DateOnly from, DateOnly to, CancellationToken ct = default, ProjectFilter? filter = null)
    {
        var r = await GetAsync(actor, from, to, ct);
        filter ??= new ProjectFilter();
        var tr = Domain.Formatting.Tr.Culture;
        var sb = new StringBuilder();
        sb.AppendLine(Csv.Row("Proje", "Müşteri", "Proje yöneticileri", "Durum", "Rev sayısı", "Gönderilen Rev", "İlk teklif (USD)", "Son teklif (USD)", "Değişim (%)", "Oluşturuldu", "Sonuçlandı", "Neden"));
        foreach (var p in r.Projects.Where(filter.Matches))
            sb.AppendLine(Csv.Row(p.Name, p.Client, p.Pms, p.Status, p.Revs.ToString(), p.SentRevs.ToString(),
                p.FirstOffer.ToString("0", tr), p.LastOffer.ToString("0", tr), p.ChangePercent?.ToString("0.0", tr) ?? "",
                p.CreatedOn.ToString("dd.MM.yyyy"), p.ClosedOn?.ToString("dd.MM.yyyy") ?? "", p.Reason ?? ""));
        return Csv.Bytes(sb);
    }
}
