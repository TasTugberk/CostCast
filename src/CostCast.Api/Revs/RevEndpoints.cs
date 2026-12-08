using System.Security.Claims;
using CostCast.Domain.Costing;
using CostCast.Domain.Model;
using CostCast.Infrastructure.Revs;
using static CostCast.Api.Projects.ProjectEndpoints;

namespace CostCast.Api.Revs;

public sealed record DecideRequest(bool UseNew);
public sealed record ImpactRequest(ChangeImpact Impact, string? CostLink);
public sealed record NoteRequest(string Text, bool Publish);
public sealed record IssueRequest(string Text, string? ArticleNo);
/// <summary>Done only: ticks the issue. With Text: fixes the text and the article (ArticleNo null = none).</summary>
public sealed record IssueUpdateRequest(bool? Done = null, string? Text = null, string? ArticleNo = null);
public sealed record NoteUpdateRequest(string Text);
public sealed record RevInfoRequest(string? Reason, DateOnly? ResponseDue);
public sealed record SendRequest(DateOnly SentOn, uint? Version = null);
public sealed record UnlockRequest(string Reason);

public static class RevEndpoints
{
    public static void MapRevEndpoints(this IEndpointRouteBuilder app)
    {
        var p = app.MapGroup("/api/projects/{pid:int}");
        var g = p.MapGroup("/revs/{n:int}");

        p.MapPost("/revs", (int pid, NewRevRequest req, ClaimsPrincipal me, RevService s, CancellationToken ct) =>
            RunRev(async () => Results.Ok(new { number = await s.OpenNextAsync(Actor(me), pid, req, ct) })));
        // Rev karşılaştırması: ?a=2&b=3 (defaults: the latest Rev and the one before it).
        p.MapGet("/compare", (int pid, int? a, int? b, ClaimsPrincipal me, RevService s, CancellationToken ct) =>
            RunRev(async () => Results.Ok(await s.CompareAsync(Actor(me), pid, a, b, ct))));
        p.MapPut("/issues/{iid:int}", (int pid, int iid, IssueUpdateRequest req, ClaimsPrincipal me, RevService s, CancellationToken ct) =>
            RunRev(async () =>
            {
                if (req.Text is not null) await s.UpdateIssueAsync(Actor(me), pid, iid, req.Text, req.ArticleNo, ct);
                if (req.Done is { } done) await s.SetIssueDoneAsync(Actor(me), pid, iid, done, ct);
                return Results.NoContent();
            }));
        p.MapDelete("/issues/{iid:int}", (int pid, int iid, ClaimsPrincipal me, RevService s, CancellationToken ct) =>
            RunRev(async () => { await s.DeleteIssueAsync(Actor(me), pid, iid, ct); return Results.NoContent(); }));

        g.MapGet("", (int pid, int n, ClaimsPrincipal me, RevService s, CancellationToken ct) =>
            RunRev(async () => Results.Ok(await s.GetAsync(Actor(me), pid, n, ct))));
        // Only the latest Rev, while it is a draft (not Rev.0); the service checks.
        g.MapDelete("", (int pid, int n, ClaimsPrincipal me, RevService s, CancellationToken ct) =>
            RunRev(async () => { await s.DeleteLatestDraftAsync(Actor(me), pid, n, ct); return Results.NoContent(); }));
        g.MapPost("/cost/preview", (int pid, int n, SaveCostRequest req, ClaimsPrincipal me, RevService s, CancellationToken ct) =>
            RunRev(async () => Results.Ok(await s.PreviewCostAsync(Actor(me), pid, n, req, ct))));
        g.MapPut("/cost", (int pid, int n, SaveCostRequest req, ClaimsPrincipal me, RevService s, CancellationToken ct) =>
            RunRev(async () => { await s.SaveCostAsync(Actor(me), pid, n, req, ct); return Results.Ok(await s.GetAsync(Actor(me), pid, n, ct)); }));
        g.MapPut("/assumptions", (int pid, int n, SaveAssumptionsRequest req, ClaimsPrincipal me, RevService s, CancellationToken ct) =>
            RunRev(async () => { await s.SaveAssumptionsAsync(Actor(me), pid, n, req, ct); return Results.Ok(await s.GetAsync(Actor(me), pid, n, ct)); }));
        g.MapPost("/title-costs", (int pid, int n, DecideRequest req, ClaimsPrincipal me, RevService s, CancellationToken ct) =>
            RunRev(async () => { await s.DecideTitleCostsAsync(Actor(me), pid, n, req.UseNew, ct); return Results.NoContent(); }));

        g.MapPost("/changes", (int pid, int n, NewContractChange req, ClaimsPrincipal me, RevService s, CancellationToken ct) =>
            RunRev(async () => Results.Ok(new { id = await s.AddContractChangeAsync(Actor(me), pid, n, req, ct) })));
        g.MapPut("/changes/{cid:int}", (int pid, int n, int cid, ImpactRequest req, ClaimsPrincipal me, RevService s, CancellationToken ct) =>
            RunRev(async () => { await s.SetImpactAsync(Actor(me), pid, n, cid, req.Impact, req.CostLink, ct); return Results.NoContent(); }));
        g.MapDelete("/changes/{cid:int}", (int pid, int n, int cid, ClaimsPrincipal me, RevService s, CancellationToken ct) =>
            RunRev(async () => { await s.DeleteContractChangeAsync(Actor(me), pid, n, cid, ct); return Results.NoContent(); }));

        g.MapPut("/payment-plan", (int pid, int n, List<PaymentItemDto> req, ClaimsPrincipal me, RevService s, CancellationToken ct) =>
            RunRev(async () => { await s.SavePaymentPlanAsync(Actor(me), pid, n, req, ct); return Results.NoContent(); }));
        g.MapPut("/offer-letter", (int pid, int n, OfferLetterSettings req, ClaimsPrincipal me, RevService s, CancellationToken ct) =>
            RunRev(async () => { await s.SaveOfferLetterSettingsAsync(Actor(me), pid, n, req, ct); return Results.NoContent(); }));

        // Files: multipart upload. The session cookie is SameSite=Strict, which blocks cross-site posts.
        g.MapPost("/documents", async (int pid, int n, DocumentKind kind, IFormFile file, ClaimsPrincipal me, RevService s, CancellationToken ct) =>
        {
            using var ms = new MemoryStream();
            if (file.Length > RevService.MaxFileBytes) return Results.Problem(detail: "Dosya 25 MB'tan büyük olamaz.", statusCode: 400);
            await file.CopyToAsync(ms, ct);
            return await RunRev(async () => Results.Ok(new { id = await s.UploadAsync(Actor(me), pid, n, kind, file.FileName, file.ContentType, ms.ToArray(), ct) }));
        }).DisableAntiforgery();
        g.MapGet("/documents/{did:int}", (int pid, int n, int did, ClaimsPrincipal me, RevService s, CancellationToken ct) =>
            RunRev(async () => { var (doc, bytes) = await s.DownloadAsync(Actor(me), pid, n, did, ct); return Results.File(bytes, doc.ContentType, doc.FileName); }));
        g.MapDelete("/documents/{did:int}", (int pid, int n, int did, ClaimsPrincipal me, RevService s, CancellationToken ct) =>
            RunRev(async () => { await s.RemoveDocumentAsync(Actor(me), pid, n, did, ct); return Results.NoContent(); }));

        g.MapPost("/notes", (int pid, int n, NoteRequest req, ClaimsPrincipal me, RevService s, CancellationToken ct) =>
            RunRev(async () => Results.Ok(new { id = await s.AddNoteAsync(Actor(me), pid, n, req.Text, req.Publish, ct) })));
        g.MapPut("/notes/{nid:int}", (int pid, int n, int nid, NoteUpdateRequest req, ClaimsPrincipal me, RevService s, CancellationToken ct) =>
            RunRev(async () => { await s.UpdateNoteAsync(Actor(me), pid, n, nid, req.Text, ct); return Results.NoContent(); }));
        g.MapDelete("/notes/{nid:int}", (int pid, int n, int nid, ClaimsPrincipal me, RevService s, CancellationToken ct) =>
            RunRev(async () => { await s.DeleteNoteAsync(Actor(me), pid, n, nid, ct); return Results.NoContent(); }));
        g.MapPut("/info", (int pid, int n, RevInfoRequest req, ClaimsPrincipal me, RevService s, CancellationToken ct) =>
            RunRev(async () => { await s.UpdateRevInfoAsync(Actor(me), pid, n, req.Reason, req.ResponseDue, ct); return Results.NoContent(); }));
        g.MapPost("/issues", (int pid, int n, IssueRequest req, ClaimsPrincipal me, RevService s, CancellationToken ct) =>
            RunRev(async () => Results.Ok(new { id = await s.AddIssueAsync(Actor(me), pid, n, req.Text, req.ArticleNo, ct) })));

        g.MapGet("/offer-letter/preview", (int pid, int n, ClaimsPrincipal me, RevService s, CancellationToken ct) =>
            RunRev(async () => Results.Ok(await s.PreviewOfferLetterAsync(Actor(me), pid, n, ct))));
        g.MapPost("/offer-letter/generate", (int pid, int n, ClaimsPrincipal me, RevService s, CancellationToken ct) =>
            RunRev(async () => Results.Ok(new { id = await s.GenerateOfferLetterAsync(Actor(me), pid, n, ct) })));

        g.MapGet("/sensitivity", (int pid, int n, ClaimsPrincipal me, RevService s, CancellationToken ct) =>
            RunRev(async () => Results.Ok(await s.SensitivityAsync(Actor(me), pid, n, ct))));

        // Pazarlık: scenarios never change the Rev until applied (draft only).
        g.MapGet("/negotiation", (int pid, int n, ClaimsPrincipal me, RevService s, CancellationToken ct) =>
            RunRev(async () => Results.Ok(await s.GetNegotiationAsync(Actor(me), pid, n, ct))));
        g.MapPost("/scenarios/preview", (int pid, int n, ScenarioChanges req, ClaimsPrincipal me, RevService s, CancellationToken ct) =>
            RunRev(async () => Results.Ok(await s.PreviewScenarioAsync(Actor(me), pid, n, req, ct))));
        g.MapPost("/scenarios", (int pid, int n, SaveScenarioRequest req, ClaimsPrincipal me, RevService s, CancellationToken ct) =>
            RunRev(async () => Results.Ok(new { id = await s.SaveScenarioAsync(Actor(me), pid, n, req, ct) })));
        g.MapDelete("/scenarios/{sid:int}", (int pid, int n, int sid, ClaimsPrincipal me, RevService s, CancellationToken ct) =>
            RunRev(async () => { await s.DeleteScenarioAsync(Actor(me), pid, n, sid, ct); return Results.NoContent(); }));
        g.MapPost("/scenarios/apply", (int pid, int n, ApplyScenarioRequest req, ClaimsPrincipal me, RevService s, CancellationToken ct) =>
            RunRev(async () => { await s.ApplyScenarioAsync(Actor(me), pid, n, req, ct); return Results.Ok(await s.GetNegotiationAsync(Actor(me), pid, n, ct)); }));
        g.MapPut("/target", (int pid, int n, TargetRequest req, ClaimsPrincipal me, RevService s, CancellationToken ct) =>
            RunRev(async () => { await s.SetTargetAsync(Actor(me), pid, n, req.TargetOffer, ct); return Results.NoContent(); }));

        g.MapPost("/send", (int pid, int n, SendRequest req, ClaimsPrincipal me, RevService s, CancellationToken ct) =>
            RunRev(async () => { await s.SendAsync(Actor(me), pid, n, req.SentOn, req.Version, ct); return Results.NoContent(); }));
        g.MapPost("/unlock", (int pid, int n, UnlockRequest req, ClaimsPrincipal me, RevService s, CancellationToken ct) =>
            RunRev(async () => { await s.UnlockAsync(Actor(me), pid, n, req.Reason, ct); return Results.NoContent(); }));
    }

    private static async Task<IResult> RunRev(Func<Task<IResult>> action)
    {
        try { return await action(); }
        catch (RevException ex) { return Results.Problem(detail: ex.Message, statusCode: ex.Status); }
    }
}
