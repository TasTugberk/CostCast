using System.Globalization;
using CostCast.Domain.Model;
using CostCast.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace CostCast.Infrastructure.AzureDevOps;

/// <summary>
/// Outbox: meeting notes marked for publishing become Azure DevOps work items. Notes of projects that are not
/// linked yet wait until the project is linked. A failure leaves the note pending (retried) with the error shown.
/// </summary>
public sealed class NotePublisher(CostCastDbContext db, IAzureDevOpsClient azure, ILogger<NotePublisher> log)
{
    private static readonly CultureInfo Tr = CultureInfo.GetCultureInfo("tr-TR");

    public async Task<int> PublishPendingAsync(int max = 20, CancellationToken ct = default)
    {
        var pending = await (from n in db.Notes
                             join r in db.Revs on n.RevId equals r.Id
                             join p in db.Projects on r.ProjectId equals p.Id
                             where n.PublishState == PublishState.Pending && p.AzureDevOpsProject != null
                             orderby n.CreatedAt
                             select new { Note = n, r.Number, p.AzureDevOpsProject, p.Name })
            .Take(max).ToListAsync(ct);

        var done = 0;
        foreach (var x in pending)
        {
            var title = $"{x.Name} · Rev.{x.Number} toplantısı · {x.Note.CreatedAt.ToLocalTime().ToString("d MMM yyyy", Tr)}";
            try
            {
                x.Note.AzureWorkItemId = await azure.CreateWorkItemAsync(x.AzureDevOpsProject!, title, x.Note.Text, ct);
                x.Note.PublishState = PublishState.Published;
                x.Note.PublishError = null;
                done++;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                log.LogWarning(ex, "Publishing note {NoteId} to Azure DevOps failed", x.Note.Id);
                x.Note.PublishError = (ex is AzureDevOpsException a ? a.Message : "Azure DevOps'a ulaşılamadı.") + " Tekrar denenecek.";
            }
        }
        await db.SaveChangesAsync(ct);
        return done;
    }
}
