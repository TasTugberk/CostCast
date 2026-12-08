using System.Security.Claims;
using CostCast.Infrastructure.Audit;
using CostCast.Infrastructure.Reports;
using static CostCast.Api.Projects.ProjectEndpoints;

namespace CostCast.Api.Reports;

/// <summary>Raporlar and Değişiklik kaydı. Both are scoped: a PM sees their own projects, leads and admins everything.</summary>
public static class ReportEndpoints
{
    public static void MapReportEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/audit", async (DateOnly? from, DateOnly? to, int? user, int? project, string? category, string? q, int? page,
            ClaimsPrincipal me, AuditService s, CancellationToken ct) =>
            Results.Ok(await s.ListAsync(Actor(me), new AuditQuery(from, to, user, project, category, q, page ?? 1), ct)));

        app.MapGet("/api/audit/csv", async (DateOnly? from, DateOnly? to, int? user, int? project, string? category, string? q,
            ClaimsPrincipal me, AuditService s, CancellationToken ct) =>
            Results.File(await s.CsvAsync(Actor(me), new AuditQuery(from, to, user, project, category, q), ct), "text/csv; charset=utf-8", "degisiklik-kaydi.csv"));

        app.MapGet("/api/reports", async (DateOnly? from, DateOnly? to, ClaimsPrincipal me, ReportService s, TimeProvider clock, CancellationToken ct) =>
        {
            var (f, t) = Period(from, to, clock);
            try { return Results.Ok(await s.GetAsync(Actor(me), f, t, ct)); }
            catch (ReportException ex) { return Results.Problem(detail: ex.Message, statusCode: 400); }
        });

        app.MapGet("/api/reports/projects/csv", async (DateOnly? from, DateOnly? to, string? q, string? durum, string? pm, ClaimsPrincipal me, ReportService s, TimeProvider clock, CancellationToken ct) =>
        {
            var (f, t) = Period(from, to, clock);
            try { return Results.File(await s.ProjectsCsvAsync(Actor(me), f, t, ct, new ReportService.ProjectFilter(q, durum, pm)), "text/csv; charset=utf-8", $"costcast-rapor-{f:yyyyMMdd}-{t:yyyyMMdd}.csv"); }
            catch (ReportException ex) { return Results.Problem(detail: ex.Message, statusCode: 400); }
        });
    }

    /// <summary>Default period: this calendar year up to today.</summary>
    private static (DateOnly From, DateOnly To) Period(DateOnly? from, DateOnly? to, TimeProvider clock)
    {
        var today = DateOnly.FromDateTime(clock.GetLocalNow().DateTime);
        return (from ?? new DateOnly(today.Year, 1, 1), to ?? today);
    }
}
