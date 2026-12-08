using Microsoft.Extensions.Options;
using System.Security.Claims;
using CostCast.Api.Auth;
using CostCast.Domain.Model;
using CostCast.Infrastructure.AzureDevOps;
using CostCast.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using CostCast.Infrastructure.Projects;

namespace CostCast.Api.Projects;

public sealed record SetPmsRequest(List<int> PmIds);
public sealed record ProjectInfoRequest(string Name, string Client);
public sealed record SetAzureRequest(string? Project);
public sealed record CloseRequest(ProjectStatus Outcome, string? Reason, string? Note);

public static class ProjectEndpoints
{
    public static void MapProjectEndpoints(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/projects");

        g.MapGet("", (int? pm, ClaimsPrincipal me, ProjectService svc, CancellationToken ct) =>
            Run(async () => Results.Ok(await svc.ListAsync(Actor(me), pm, ct))));

        g.MapGet("/{id:int}", (int id, ClaimsPrincipal me, ProjectService svc, CancellationToken ct) =>
            Run(async () => Results.Ok(await svc.GetAsync(Actor(me), id, ct))));

        g.MapPost("", (NewProject req, ClaimsPrincipal me, ProjectService svc, IAzureDevOpsClient az, CancellationToken ct) =>
            Run(async () =>
            {
                if (!az.Available && !string.IsNullOrWhiteSpace(req.AzureDevOpsProject)) return AzureOff();
                return Results.Ok(new { id = await svc.CreateAsync(Actor(me), req, ct) });
            }));

        // Only a project nothing was sent from (opened by mistake); the service checks.
        g.MapDelete("/{id:int}", (int id, ClaimsPrincipal me, ProjectService svc, CancellationToken ct) =>
            Run(async () => { await svc.DeleteAsync(Actor(me), id, ct); return Results.NoContent(); }));

        g.MapPut("/{id:int}/info", (int id, ProjectInfoRequest req, ClaimsPrincipal me, ProjectService svc, CancellationToken ct) =>
            Run(async () => { await svc.UpdateInfoAsync(Actor(me), id, req.Name, req.Client, ct); return Results.NoContent(); }));

        g.MapPut("/{id:int}/pms", (int id, SetPmsRequest req, ClaimsPrincipal me, ProjectService svc, CancellationToken ct) =>
            Run(async () => { await svc.SetPmsAsync(Actor(me), id, req.PmIds ?? [], ct); return Results.NoContent(); }));

        // Removing a link always works; linking needs Azure DevOps to be on.
        g.MapPut("/{id:int}/azure", (int id, SetAzureRequest req, ClaimsPrincipal me, ProjectService svc, IAzureDevOpsClient az, CancellationToken ct) =>
            Run(async () =>
            {
                if (!az.Available && !string.IsNullOrWhiteSpace(req.Project)) return AzureOff();
                await svc.SetAzureProjectAsync(Actor(me), id, req.Project, ct);
                return Results.NoContent();
            }));

        g.MapPost("/{id:int}/close", (int id, CloseRequest req, ClaimsPrincipal me, ProjectService svc, CancellationToken ct) =>
            Run(async () => { await svc.CloseAsync(Actor(me), id, req.Outcome, req.Reason, req.Note, ct); return Results.NoContent(); }));

        g.MapPost("/{id:int}/reopen", (int id, ClaimsPrincipal me, ProjectService svc, CancellationToken ct) =>
            Run(async () => { await svc.ReopenAsync(Actor(me), id, ct); return Results.NoContent(); }));

        // Ekip görünümü: all projects summarised per PM (team leaders and admins).
        app.MapGet("/api/team", async (ClaimsPrincipal me, ProjectService svc, CancellationToken ct) =>
        {
            var all = await svc.ListAsync(Actor(me), null, ct);
            var pms = await svc.ProjectManagersAsync(ct);
            bool Open(ProjectListItem p) => p.State is "us" or "them";
            // Offers are USD; the TL equivalent uses each Rev's own rate.
            decimal Tl(ProjectListItem p) => p.LatestRev is { } r ? r.Offer * r.UsdRate : 0;
            var perPm = pms.Select(pm =>
            {
                var mine = all.Where(p => p.Pms.Any(x => x.Id == pm.Id)).ToList();
                var next = mine.Where(p => p.State == "us" && p.LatestRev?.ResponseDue is not null).OrderBy(p => p.LatestRev!.ResponseDue).FirstOrDefault();
                return new
                {
                    pm.Id, pm.Name, Projects = mine.Count, Shared = mine.Count(p => p.Pms.Count > 1),
                    Us = mine.Count(p => p.State == "us"), Them = mine.Count(p => p.State == "them"), Won = mine.Count(p => p.State == "won"),
                    Lost = mine.Count(p => p.State is "lost" or "cancelled"),
                    OpenTotal = mine.Where(Open).Sum(p => p.LatestRev?.Offer ?? 0), OpenTl = mine.Where(Open).Sum(Tl),
                    Next = next is null ? null : new { next.Id, next.Name, Due = next.LatestRev!.ResponseDue }
                };
            }).ToList();
            var open = all.Where(Open).OrderBy(p => p.State == "us" ? 0 : 1).ThenBy(p => p.LatestRev?.ResponseDue ?? p.LatestRev?.SentOn).ToList();
            return Results.Ok(new
            {
                Totals = new
                {
                    Open = open.Sum(p => p.LatestRev?.Offer ?? 0), OpenTl = open.Sum(Tl), Us = all.Count(p => p.State == "us"), Them = all.Count(p => p.State == "them"),
                    Closed = all.Count(p => p.State is "won" or "lost" or "cancelled"), WonCount = all.Count(p => p.State == "won"), WonTotal = all.Where(p => p.State == "won").Sum(p => p.LatestRev?.Offer ?? 0)
                },
                Pms = perPm, Projects = all
            });
        }).RequireAuthorization(Auth.Policies.TeamLead);

        app.MapGet("/api/people/project-managers", async (ProjectService svc, CancellationToken ct) => Results.Ok(await svc.ProjectManagersAsync(ct)));

        // Whether the screens show the Azure DevOps parts at all.
        app.MapGet("/api/azure/status", (IAzureDevOpsClient az) => Results.Ok(new { enabled = az.Available }));

        // "linked": already used by a CostCast project (any PM's), so it isn't picked twice by mistake.
        app.MapGet("/api/azure/projects", async (ClaimsPrincipal me, IAzureDevOpsClient az, AzureTokenService tokens, IOptions<AzureDevOpsOptions> o, CostCastDbContext db, CancellationToken ct) =>
        {
            if (!az.Available) return Results.Ok(Array.Empty<object>());
            var linked = (await db.Projects.Where(p => p.AzureDevOpsProject != null).Select(p => p.AzureDevOpsProject!).ToListAsync(ct)).ToHashSet();
            // "UserPat" mode: the user's own token, so the list is the projects this user can see.
            string? token = null;
            if (o.Value.Enabled && o.Value.PerUser)
            {
                token = await tokens.TokenAsync(me.UserId(), ct);
                if (token is null)
                    return Results.Problem(detail: "Azure DevOps projelerinizi görmek için Hesabım sayfasından Azure DevOps anahtarınızı girin.", statusCode: 409,
                        extensions: new Dictionary<string, object?> { ["code"] = "azure-token-missing" });
            }
            IReadOnlyList<AzureProject> projects;
            // The server being down must not break creating a CostCast project: the picker shows the message instead.
            try { projects = await az.ListProjectsAsync(token, ct); }
            catch (AzureDevOpsException ex)
            {
                if (ex.TokenRejected && token is not null) await tokens.MarkRejectedAsync(me.UserId(), ex.Message, ct);
                return Results.Problem(detail: ex.Message, statusCode: ex.TokenRejected ? 409 : 503,
                    extensions: new Dictionary<string, object?> { ["code"] = ex.TokenRejected ? "azure-token-invalid" : "azure-unavailable" });
            }
            return Results.Ok(projects.Select(p => new { p.Name, p.Description, p.LastUpdated, url = az.ProjectUrl(p.Name), linked = linked.Contains(p.Name) }));
        });
    }

    private static IResult AzureOff() =>
        Results.Problem(detail: "CostCast'te Azure DevOps bağlantısı açık değil; proje Azure DevOps'a bağlanamaz.", statusCode: 400);

    public static Actor Actor(ClaimsPrincipal me) => new(me.UserId(),
        me.FindAll(ClaimTypes.Role).Aggregate(UserRoles.None, (acc, c) => Enum.TryParse<UserRoles>(c.Value, out var r) ? acc | r : acc));

    public static async Task<IResult> Run(Func<Task<IResult>> action)
    {
        try { return await action(); }
        catch (ProjectException ex) { return Results.Problem(detail: ex.Message, statusCode: ex.NotFound ? 404 : 400); }
    }
}
