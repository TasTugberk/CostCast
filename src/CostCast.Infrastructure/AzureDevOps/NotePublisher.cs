using System.Globalization;
using System.Net;
using CostCast.Domain.Model;
using CostCast.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CostCast.Infrastructure.AzureDevOps;

/// <summary>
/// Outbox: meeting notes marked for publishing become Azure DevOps work items. Notes of projects that are not
/// linked yet wait until the project is linked. In "UserPat" mode a note waits for its author's token (left out of
/// the queue, so it can't block others). A server or network problem leaves the note pending (retried); a permanent
/// refusal (no permission, project not found) marks it failed until the link or the author's token changes.
/// </summary>
public sealed class NotePublisher(CostCastDbContext db, IAzureDevOpsClient azure, AzureTokenService tokens, IOptions<AzureDevOpsOptions> options, ILogger<NotePublisher> log)
{
    private static readonly CultureInfo Tr = CultureInfo.GetCultureInfo("tr-TR");

    public async Task<int> PublishPendingAsync(int max = 20, CancellationToken ct = default)
    {
        if (!azure.Available) return 0; // Azure DevOps is off: notes stay in CostCast

        var perUser = options.Value.Enabled && options.Value.PerUser;
        var linked = from n in db.Notes
                     join r in db.Revs on n.RevId equals r.Id
                     join p in db.Projects on r.ProjectId equals p.Id
                     join u in db.Users on n.AuthorId equals u.Id
                     where n.PublishState == PublishState.Pending && p.AzureDevOpsProject != null
                     select new { Note = n, r.Number, p.AzureDevOpsProject, p.Name, Author = u.DisplayName, HasToken = u.AzureToken != null && u.AzureTokenError == null };

        if (perUser)
        {
            // Say why these wait, without letting them take places in the queue.
            foreach (var w in await linked.Where(x => !x.HasToken).Take(200).ToListAsync(ct))
                w.Note.PublishError = $"{w.Author} için geçerli bir Azure DevOps anahtarı yok; Hesabım sayfasından girilince yayımlanır.";
        }

        var pending = await linked.Where(x => !perUser || x.HasToken).OrderBy(x => x.Note.CreatedAt).Take(max).ToListAsync(ct);
        var done = 0;
        foreach (var x in pending)
        {
            var title = $"{x.Name} · Rev.{x.Number} toplantısı · {x.Note.CreatedAt.ToLocalTime().ToString("d MMM yyyy", Tr)}";
            // "UserPat" mode: the note is published with its author's own token, so Azure shows the PM as its creator.
            string? token = null;
            if (perUser)
            {
                token = await tokens.TokenAsync(x.Note.AuthorId, ct);
                if (token is null) { x.Note.PublishError = $"{x.Author} için kayıtlı Azure DevOps anahtarı okunamadı; Hesabım sayfasından yeniden girin."; continue; }
            }
            try
            {
                x.Note.AzureWorkItemId = await azure.CreateWorkItemAsync(x.AzureDevOpsProject!, title, x.Note.Text, token, ct);
                x.Note.PublishState = PublishState.Published;
                x.Note.PublishError = null;
                done++;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                log.LogWarning(ex, "Publishing note {NoteId} to Azure DevOps failed", x.Note.Id);
                if (ex is AzureDevOpsException { TokenRejected: true } && token is not null)
                {
                    await tokens.MarkRejectedAsync(x.Note.AuthorId, ex.Message, ct);
                    x.Note.PublishError = ex.Message;
                }
                else if (ex is AzureDevOpsException { Status: HttpStatusCode.Forbidden or HttpStatusCode.NotFound } permanent)
                {
                    x.Note.PublishState = PublishState.Failed;
                    x.Note.PublishError = permanent.Message + " Proje bağlantısı ya da anahtar değişince yeniden denenir.";
                }
                else
                    x.Note.PublishError = (ex is AzureDevOpsException a ? a.Message : "Azure DevOps'a ulaşılamadı.") + " Tekrar denenecek.";
            }
        }
        await db.SaveChangesAsync(ct);
        return done;
    }

    /// <summary>Failed notes of a project go back to the queue (its Azure DevOps link changed).</summary>
    /// <remarks>Marks them; the caller saves.</remarks>
    public static async Task RetryProjectAsync(CostCastDbContext db, int projectId, CancellationToken ct)
    {
        var revIds = db.Revs.Where(r => r.ProjectId == projectId).Select(r => r.Id);
        foreach (var n in await db.Notes.Where(n => n.PublishState == PublishState.Failed && revIds.Contains(n.RevId)).ToListAsync(ct))
            n.PublishState = PublishState.Pending;
    }

    /// <summary>Failed notes of an author go back to the queue (they saved a new token). Marks them; the caller saves.</summary>
    public static async Task RetryAuthorAsync(CostCastDbContext db, int userId, CancellationToken ct)
    {
        foreach (var n in await db.Notes.Where(n => n.PublishState == PublishState.Failed && n.AuthorId == userId).ToListAsync(ct))
            n.PublishState = PublishState.Pending;
    }
}
