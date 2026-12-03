using System.Security.Claims;
using CostCast.Api.Auth;
using CostCast.Infrastructure.Catalog;

namespace CostCast.Api.Catalog;

public sealed record AddTableRequest(DateOnly EffectiveFrom, List<TitleCostEntryRow> Entries);
public sealed record AddTitleRequest(string Name, decimal MonthlyCost);
public sealed record AddUnitRequest(string Name);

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
            tables = await svc.TablesAsync(ct),
            rates = await svc.RatesAsync(ct)
        }));

        g.MapPost("/title-costs", (AddTableRequest req, ClaimsPrincipal me, CatalogService svc, CancellationToken ct) =>
            Run(async () => Results.Ok(await svc.AddTableAsync(me.UserId(), req.EffectiveFrom, req.Entries ?? [], ct))))
            .RequireAuthorization(Policies.TeamLead);

        g.MapPost("/titles", (AddTitleRequest req, ClaimsPrincipal me, CatalogService svc, CancellationToken ct) =>
            Run(async () => Results.Ok(await svc.AddTitleAsync(me.UserId(), req.Name, req.MonthlyCost, ct))))
            .RequireAuthorization(Policies.TeamLead);

        g.MapPost("/units", (AddUnitRequest req, ClaimsPrincipal me, CatalogService svc, CancellationToken ct) =>
            Run(async () => Results.Ok(await svc.AddUnitAsync(me.UserId(), req.Name, ct))))
            .RequireAuthorization(Policies.TeamLead);

        g.MapPut("/rates", (DefaultRates req, ClaimsPrincipal me, CatalogService svc, CancellationToken ct) =>
            Run(async () => Results.Ok(await svc.SaveRatesAsync(me.UserId(), req, ct))))
            .RequireAuthorization(Policies.TeamLead);
    }

    private static async Task<IResult> Run(Func<Task<IResult>> action)
    {
        try { return await action(); }
        catch (CatalogException ex) { return Results.Problem(detail: ex.Message, statusCode: StatusCodes.Status400BadRequest); }
    }
}
