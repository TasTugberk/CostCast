using System.Security.Claims;
using CostCast.Api.Auth;
using CostCast.Domain.Model;
using CostCast.Infrastructure.AzureDevOps;
using CostCast.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using CostCast.Infrastructure.Projects;

namespace CostCast.Api.Projects;

public sealed record SetPmsRequest(List<int> PmIds);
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

        g.MapPost("", (NewProject req, ClaimsPrincipal me, ProjectService svc, CancellationToken ct) =>
            Run(async () => Results.Ok(new { id = await svc.CreateAsync(Actor(me), req, ct) })));

        g.MapPut("/{id:int}/pms", (int id, SetPmsRequest req, ClaimsPrincipal me, ProjectService svc, CancellationToken ct) =>
            Run(async () => { await svc.SetPmsAsync(Actor(me), id, req.PmIds ?? [], ct); return Results.NoContent(); }));

        g.MapPut("/{id:int}/azure", (int id, SetAzureRequest req, ClaimsPrincipal me, ProjectService svc, CancellationToken ct) =>
            Run(async () => { await svc.SetAzureProjectAsync(Actor(me), id, req.Project, ct); return Results.NoContent(); }));

        g.MapPost("/{id:int}/close", (int id, CloseRequest req, ClaimsPrincipal me, ProjectService svc, CancellationToken ct) =>
            Run(async () => { await svc.CloseAsync(Actor(me), id, req.Outcome, req.Reason, req.Note, ct); return Results.NoContent(); }));

        g.MapPost("/{id:int}/reopen", (int id, ClaimsPrincipal me, ProjectService svc, CancellationToken ct) =>
            Run(async () => { await svc.ReopenAsync(Actor(me), id, ct); return Results.NoContent(); }));

        app.MapGet("/api/people/project-managers", async (ProjectService svc, CancellationToken ct) => Results.Ok(await svc.ProjectManagersAsync(ct)));

        // "linked": already used by a CostCast project (any PM's), so it isn't picked twice by mistake.
        app.MapGet("/api/azure/projects", async (IAzureDevOpsClient az, CostCastDbContext db, CancellationToken ct) =>
        {
            var linked = (await db.Projects.Where(p => p.AzureDevOpsProject != null).Select(p => p.AzureDevOpsProject!).ToListAsync(ct)).ToHashSet();
            return Results.Ok((await az.ListProjectsAsync(ct)).Select(p => new { p.Name, p.Description, p.LastUpdated, url = az.ProjectUrl(p.Name), linked = linked.Contains(p.Name) }));
        });
    }

    public static Actor Actor(ClaimsPrincipal me) => new(me.UserId(),
        me.FindAll(ClaimTypes.Role).Aggregate(UserRoles.None, (acc, c) => Enum.TryParse<UserRoles>(c.Value, out var r) ? acc | r : acc));

    public static async Task<IResult> Run(Func<Task<IResult>> action)
    {
        try { return await action(); }
        catch (ProjectException ex) { return Results.Problem(detail: ex.Message, statusCode: ex.NotFound ? 404 : 400); }
    }
}
