using System.Security.Claims;
using CostCast.Api.Auth;
using CostCast.Domain.Model;
using CostCast.Infrastructure.Users;

namespace CostCast.Api.Admin;

public sealed record UserDto(int Id, string Account, string DisplayName, string? Email, string[] Roles, bool Active, DateTimeOffset? LastSignInAt);
public sealed record AddUserRequest(string Account, string? DisplayName, string[] Roles);
public sealed record UpdateUserRequest(string[] Roles, bool Active);

public static class UserEndpoints
{
    public static void MapUserEndpoints(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/admin/users").RequireAuthorization(Policies.Admin);

        g.MapGet("", async (UserAdminService svc, CancellationToken ct) =>
            Results.Ok((await svc.ListAsync(ct)).Select(ToDto)));

        g.MapPost("", async (AddUserRequest req, ClaimsPrincipal me, UserAdminService svc, CancellationToken ct) =>
            await Run(async () => Results.Ok(ToDto(await svc.AddAsync(me.UserId(), req.Account, req.DisplayName, ParseRoles(req.Roles), ct)))));

        g.MapPut("/{id:int}", async (int id, UpdateUserRequest req, ClaimsPrincipal me, UserAdminService svc, CancellationToken ct) =>
            await Run(async () => Results.Ok(ToDto(await svc.UpdateAsync(me.UserId(), id, ParseRoles(req.Roles), req.Active, ct)))));
    }

    private static async Task<IResult> Run(Func<Task<IResult>> action)
    {
        try { return await action(); }
        catch (UserAdminException ex) { return Results.Problem(detail: ex.Message, statusCode: StatusCodes.Status400BadRequest); }
    }

    private static UserRoles ParseRoles(string[]? roles) =>
        (roles ?? []).Aggregate(UserRoles.None, (acc, r) => Enum.TryParse<UserRoles>(r, out var v) ? acc | v : acc);

    private static UserDto ToDto(UserRow u) => new(u.Id, u.Account, u.DisplayName, u.Email,
        Enum.GetValues<UserRoles>().Where(r => r != UserRoles.None && u.Roles.HasFlag(r)).Select(r => r.ToString()).ToArray(),
        u.Active, u.LastSignInAt);
}
