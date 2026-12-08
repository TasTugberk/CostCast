using System.Security.Claims;
using CostCast.Api.Auth;
using CostCast.Infrastructure.Catalog;
using CostCast.Infrastructure.Revs;

namespace CostCast.Api.Catalog;

public sealed record AddTableRequest(DateOnly EffectiveFrom, List<TitleCostEntryRow> Entries);
public sealed record AddTitleRequest(string Name, decimal MonthlyCost);
public sealed record AddUnitRequest(string Name);
public sealed record RenameRequest(string Name);
public sealed record CategoryRequest(string Name, bool? Active);
/// <param name="Direction">-1 up, +1 down.</param>
public sealed record MoveRequest(int Direction);

/// <summary>Unvanlar ve Maliyetler. Everyone signed in can read; team leaders and admins can change.</summary>
public static class CatalogEndpoints
{
    public static void MapCatalogEndpoints(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/catalog");

        g.MapGet("", async (CatalogService svc, CancellationToken ct) => Results.Ok(new
        {
            titles = await svc.TitlesAsync(ct),
            units = await svc.UnitsAsync(ct),
            categories = await svc.CategoriesAsync(ct),
            tables = await svc.TablesAsync(ct),
            rates = await svc.RatesAsync(ct)
        }));

        g.MapPost("/title-costs", (AddTableRequest req, ClaimsPrincipal me, CatalogService svc, CancellationToken ct) =>
            Run(async () => Results.Ok(await svc.AddTableAsync(me.UserId(), req.EffectiveFrom, req.Entries ?? [], ct))))
            .RequireAuthorization(Policies.TeamLead);

        // Before saving: what the new amounts would do to every draft Rev's offer. Nothing is saved.
        g.MapPost("/title-costs/impact", async (AddTableRequest req, RevService revs, CancellationToken ct) =>
            Results.Ok(await revs.TitleCostImpactAsync(req.EffectiveFrom, req.Entries ?? [], ct)))
            .RequireAuthorization(Policies.TeamLead);

        g.MapPost("/titles",(AddTitleRequest req, ClaimsPrincipal me, CatalogService svc, CancellationToken ct) =>
            Run(async () => Results.Ok(await svc.AddTitleAsync(me.UserId(), req.Name, req.MonthlyCost, ct))))
            .RequireAuthorization(Policies.TeamLead);

        // Fixing names, and removing what was added by mistake (only while nothing uses it).
        g.MapPut("/titles/{id:int}", (int id, RenameRequest req, ClaimsPrincipal me, CatalogService svc, CancellationToken ct) =>
            Run(async () => Results.Ok(await svc.RenameTitleAsync(me.UserId(), id, req.Name, ct))))
            .RequireAuthorization(Policies.TeamLead);
        g.MapDelete("/titles/{id:int}", (int id, ClaimsPrincipal me, CatalogService svc, CancellationToken ct) =>
            Run(async () => { await svc.DeleteTitleAsync(me.UserId(), id, ct); return Results.NoContent(); }))
            .RequireAuthorization(Policies.TeamLead);
        g.MapPut("/units/{id:int}", (int id, RenameRequest req, ClaimsPrincipal me, CatalogService svc, CancellationToken ct) =>
            Run(async () => Results.Ok(await svc.RenameUnitAsync(me.UserId(), id, req.Name, ct))))
            .RequireAuthorization(Policies.TeamLead);
        g.MapDelete("/units/{id:int}", (int id, ClaimsPrincipal me, CatalogService svc, CancellationToken ct) =>
            Run(async () => { await svc.DeleteUnitAsync(me.UserId(), id, ct); return Results.NoContent(); }))
            .RequireAuthorization(Policies.TeamLead);
        g.MapDelete("/title-costs/{id:int}", (int id, ClaimsPrincipal me, CatalogService svc, CancellationToken ct) =>
            Run(async () => { await svc.DeleteTableAsync(me.UserId(), id, ct); return Results.NoContent(); }))
            .RequireAuthorization(Policies.TeamLead);

        g.MapPost("/units", (AddUnitRequest req, ClaimsPrincipal me, CatalogService svc, CancellationToken ct) =>
            Run(async () => Results.Ok(await svc.AddUnitAsync(me.UserId(), req.Name, ct))))
            .RequireAuthorization(Policies.TeamLead);

        g.MapPut("/rates", (DefaultRates req, ClaimsPrincipal me, CatalogService svc, CancellationToken ct) =>
            Run(async () => Results.Ok(await svc.SaveRatesAsync(me.UserId(), req, ct))))
            .RequireAuthorization(Policies.TeamLead);

        // Diğer gider kategorileri: everyone reads them with the catalog; only admins change them.
        g.MapPost("/categories", (CategoryRequest req, ClaimsPrincipal me, CatalogService svc, CancellationToken ct) =>
            Run(async () => Results.Ok(await svc.AddCategoryAsync(me.UserId(), req.Name, ct))))
            .RequireAuthorization(Policies.Admin);
        g.MapPut("/categories/{id:int}", (int id, CategoryRequest req, ClaimsPrincipal me, CatalogService svc, CancellationToken ct) =>
            Run(async () => Results.Ok(await svc.UpdateCategoryAsync(me.UserId(), id, req.Name, req.Active ?? true, ct))))
            .RequireAuthorization(Policies.Admin);
        g.MapPost("/categories/{id:int}/move", (int id, MoveRequest req, ClaimsPrincipal me, CatalogService svc, CancellationToken ct) =>
            Run(async () => Results.Ok(await svc.MoveCategoryAsync(me.UserId(), id, req.Direction, ct))))
            .RequireAuthorization(Policies.Admin);
        g.MapDelete("/categories/{id:int}", (int id, ClaimsPrincipal me, CatalogService svc, CancellationToken ct) =>
            Run(async () => { await svc.DeleteCategoryAsync(me.UserId(), id, ct); return Results.NoContent(); }))
            .RequireAuthorization(Policies.Admin);
    }

    private static async Task<IResult> Run(Func<Task<IResult>> action)
    {
        try { return await action(); }
        catch (CatalogException ex) { return Results.Problem(detail: ex.Message, statusCode: StatusCodes.Status400BadRequest); }
    }
}
