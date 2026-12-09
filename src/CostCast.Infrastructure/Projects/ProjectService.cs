using CostCast.Domain.Model;
using CostCast.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace CostCast.Infrastructure.Projects;

/// <summary>A rule was broken; the message is shown to the user as is (Turkish).</summary>
public sealed class ProjectException(string message, bool notFound = false) : Exception(message)
{
    public bool NotFound { get; } = notFound;
}

/// <summary>Who is acting. PMs see and change only their own projects; team leaders and admins see all.</summary>
public sealed record Actor(int Id, UserRoles Roles)
{
    public bool SeesAll => (Roles & (UserRoles.TeamLead | UserRoles.Admin)) != 0;
}

public sealed record PersonRef(int Id, string Name);

public sealed record RevSummary(int Id, int Number, RevKind Kind, RevStatus Status, DateOnly? ReceivedOn, DateOnly? ResponseDue, DateOnly? SentOn, decimal Offer, int People, decimal PersonMonths, decimal UsdRate, DateOnly ProjectStart, int DurationMonths);

/// <summary>"Sıra bizde" (us), "Müşteride" (them), or the outcome (won, lost, cancelled).</summary>
public sealed record ProjectListItem(int Id, string Name, string Client, string State, List<PersonRef> Pms, List<string> Units,
    DateOnly PlannedStart, int DurationMonths, RevSummary? LatestRev, string? OutcomeReason);

public sealed record ProjectDetail(int Id, string Name, string Client, string State, ProjectStatus Status, string? OutcomeReason, string? OutcomeNote,
    DateTimeOffset? ClosedAt, List<PersonRef> Pms, List<PersonRef> Units, DateOnly PlannedStart, int DurationMonths, string? AzureDevOpsProject,
    DateTimeOffset CreatedAt, List<RevSummary> Revs, decimal UsdRate, List<OpenIssueRow>? OpenIssues = null);

/// <summary>An open issue (Açık konu) on the project page: what, about which article, opened in which Rev.</summary>
public sealed record OpenIssueRow(int Id, string Text, string? ArticleNo, int? RevNumber);

public sealed record NewProject(string Name, string Client, DateOnly PlannedStart, int DurationMonths, List<int> PmIds, List<int> UnitIds,
    RevKind FirstRevKind, DateOnly? ResponseDue, string? AzureDevOpsProject);

public sealed class ProjectService(CostCastDbContext db, RevCalculator calc, TimeProvider clock)
{
    public const int MaxPms = 2;

    public async Task<List<PersonRef>> ProjectManagersAsync(CancellationToken ct = default) =>
        await db.Users.Where(u => u.Active && (u.Roles & UserRoles.ProjectManager) != 0)
            .OrderBy(u => u.DisplayName).Select(u => new PersonRef(u.Id, u.DisplayName)).ToListAsync(ct);

    public async Task<List<ProjectListItem>> ListAsync(Actor actor, int? pmFilter = null, CancellationToken ct = default)
    {
        var q = db.Projects.AsNoTracking()
            .Include(p => p.Members).ThenInclude(m => m.User)
            .Include(p => p.Units).ThenInclude(u => u.Unit)
            .Include(p => p.Revs)
            .AsSplitQuery();
        if (!actor.SeesAll) q = q.Where(p => p.Members.Any(m => m.UserId == actor.Id));
        else if (pmFilter is { } pm) q = q.Where(p => p.Members.Any(m => m.UserId == pm));

        var projects = await q.OrderByDescending(p => p.CreatedAt).ToListAsync(ct);
        var latestIds = projects.Select(p => p.Revs.OrderByDescending(r => r.Number).FirstOrDefault()?.Id).OfType<int>().ToList();
        var costs = await calc.CalculateAsync(latestIds, ct);

        return projects.Select(p =>
        {
            var latest = p.Revs.OrderByDescending(r => r.Number).FirstOrDefault();
            return new ProjectListItem(p.Id, p.Name, p.Client, State(p, latest), Pms(p), p.Units.Select(u => u.Unit!.Name).OrderBy(n => n).ToList(),
                p.PlannedStart, p.DurationMonths, latest is null ? null : Summary(latest, costs), p.OutcomeReason);
        }).ToList();
    }

    public async Task<ProjectDetail> GetAsync(Actor actor, int id, CancellationToken ct = default)
    {
        var p = await Load(actor, id, ct);
        var costs = await calc.CalculateAsync(p.Revs.Select(r => r.Id).ToList(), ct);
        var revs = p.Revs.OrderByDescending(r => r.Number).Select(r => Summary(r, costs)).ToList();
        var usd = p.Revs.OrderByDescending(r => r.Number).FirstOrDefault()?.Assumptions.UsdRate
            ?? (await db.Settings.SingleAsync(ct)).UsdRate;
        return new ProjectDetail(p.Id, p.Name, p.Client, State(p, p.Revs.OrderByDescending(r => r.Number).FirstOrDefault()), p.Status,
            p.OutcomeReason, p.OutcomeNote, p.ClosedAt, Pms(p),
            p.Units.Select(u => new PersonRef(u.UnitId, u.Unit!.Name)).OrderBy(u => u.Name).ToList(),
            p.PlannedStart, p.DurationMonths, p.AzureDevOpsProject, p.CreatedAt, revs, usd, await OpenIssues(p, ct));
    }

    private async Task<List<OpenIssueRow>> OpenIssues(Project p, CancellationToken ct)
    {
        var numbers = p.Revs.ToDictionary(r => r.Id, r => r.Number);
        return (await db.Issues.AsNoTracking().Where(i => i.ProjectId == p.Id && !i.Done).OrderBy(i => i.Id).ToListAsync(ct))
            .Select(i => new OpenIssueRow(i.Id, i.Text, i.ArticleNo, i.RevId is { } r ? numbers.GetValueOrDefault(r) : null)).ToList();
    }

    /// <summary>Creates the project and its first round, Rev.0 (draft), with today's default rates and the latest title costs.</summary>
    public async Task<int> CreateAsync(Actor actor, NewProject req, CancellationToken ct = default)
    {
        var name = (req.Name ?? "").Trim();
        var client = (req.Client ?? "").Trim();
        if (name.Length == 0) throw new ProjectException("Proje adını girin.");
        if (client.Length == 0) throw new ProjectException("Müşteriyi girin.");
        if (name.Length > 200 || client.Length > 200) throw new ProjectException("Proje adı ve müşteri en fazla 200 karakter olabilir.");
        if (req.DurationMonths is < 1 or > 120) throw new ProjectException("Süre 1 ile 120 ay arasında olmalı.");
        if (req.FirstRevKind == RevKind.PriceOnly) throw new ProjectException("İlk Rev, sözleşme ya da şartnameyle başlar.");
        if (req.ResponseDue is { } due && due < DateOnly.FromDateTime(clock.GetLocalNow().DateTime)) throw new ProjectException("Son yanıt tarihi bugünden önce olamaz.");
        if (await db.Projects.AnyAsync(p => p.Name == name && p.Client == client && p.Status == ProjectStatus.Open, ct))
            throw new ProjectException("Bu müşteriyle aynı adda açık bir proje zaten var.");

        var pmIds = req.PmIds.Distinct().ToList();
        // A PM who creates a project is always one of its PMs.
        if (!actor.SeesAll && !pmIds.Contains(actor.Id)) pmIds.Insert(0, actor.Id);
        await ValidatePms(pmIds, ct);

        var unitIds = req.UnitIds.Distinct().ToList();
        if (unitIds.Count == 0) throw new ProjectException("En az bir birim seçin.");
        if (await db.Units.CountAsync(u => unitIds.Contains(u.Id) && u.Active, ct) != unitIds.Count) throw new ProjectException("Tanımlı olmayan bir birim seçildi.");

        var settings = await db.Settings.SingleAsync(ct);
        var latestTable = await db.TitleCostTables.OrderByDescending(t => t.EffectiveFrom).FirstOrDefaultAsync(ct)
            ?? throw new ProjectException("Önce Unvanlar ve Maliyetler sayfasında bir tablo kaydedilmeli.");
        var now = clock.GetUtcNow();
        var today = DateOnly.FromDateTime(clock.GetLocalNow().DateTime);
        var start = new DateOnly(req.PlannedStart.Year, req.PlannedStart.Month, 1);

        var project = new Project
        {
            Name = name, Client = client, PlannedStart = start, DurationMonths = req.DurationMonths, Status = ProjectStatus.Open,
            AzureDevOpsProject = string.IsNullOrWhiteSpace(req.AzureDevOpsProject) ? null : req.AzureDevOpsProject.Trim(),
            CreatedAt = now,
            Members = pmIds.Select(id => new ProjectMember { UserId = id }).ToList(),
            Units = unitIds.Select(id => new ProjectUnit { UnitId = id }).ToList(),
            Revs =
            [
                new Rev
                {
                    Number = 0, Kind = req.FirstRevKind, Status = RevStatus.Draft, ReceivedOn = today, ResponseDue = req.ResponseDue,
                    CreatedAt = now, CreatedById = actor.Id,
                    Assumptions = new RevAssumptions
                    {
                        ProjectStart = start, DurationMonths = req.DurationMonths, PriceDate = new DateOnly(today.Year, today.Month, 1),
                        SalaryRaises = settings.SalaryRaises, PriceIncreasePercent = settings.PriceIncreasePercent,
                        KurumPayiPercent = settings.KurumPayiPercent, TolerancePercent = settings.TolerancePercent,
                        UsdRate = settings.UsdRate, UsdRateDate = settings.UsdRateDate, TitleCostTableId = latestTable.Id
                    },
                    PaymentPlan =
                    [
                        new PaymentPlanItem { Condition = "Sözleşme imzalandığında", Percent = 30, SortOrder = 1 },
                        new PaymentPlanItem { Condition = "Fabrika kabul testi tamamlandığında", Percent = 40, SortOrder = 2 },
                        new PaymentPlanItem { Condition = "Saha kabul testi tamamlandığında", Percent = 30, SortOrder = 3 }
                    ]
                }
            ]
        };
        db.Projects.Add(project);
        Audit(actor, "project.create", project, $"{name} · {client}");
        await db.SaveChangesAsync(ct);
        return project.Id;
    }

    public async Task SetPmsAsync(Actor actor, int id, List<int> pmIds, CancellationToken ct = default)
    {
        var p = await Load(actor, id, ct, track: true);
        pmIds = pmIds.Distinct().ToList();
        await ValidatePms(pmIds, ct);
        if (!actor.SeesAll && !pmIds.Contains(actor.Id))
            throw new ProjectException("Kendinizi projeden çıkaramazsınız; bunu diğer PM ya da takım lideri yapabilir.");
        db.RemoveRange(p.Members.Where(m => !pmIds.Contains(m.UserId)));
        foreach (var uid in pmIds.Where(uid => p.Members.All(m => m.UserId != uid))) p.Members.Add(new ProjectMember { UserId = uid });
        Audit(actor, "project.pms", p, string.Join(",", pmIds));
        await db.SaveChangesAsync(ct);
    }

    public async Task SetAzureProjectAsync(Actor actor, int id, string? azureProject, CancellationToken ct = default)
    {
        var p = await Load(actor, id, ct, track: true);
        p.AzureDevOpsProject = string.IsNullOrWhiteSpace(azureProject) ? null : azureProject.Trim();
        if (p.AzureDevOpsProject is { Length: > 200 }) throw new ProjectException("Azure DevOps proje adı çok uzun.");
        Audit(actor, "project.azure", p, p.AzureDevOpsProject ?? "(bağlantı kaldırıldı)");
        await AzureDevOps.NotePublisher.RetryProjectAsync(db, id, ct); // notes refused for the old link are tried again
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Sonuçlandır: won (the last sent Rev is the accepted offer), lost or cancelled (reason required).</summary>
    public async Task CloseAsync(Actor actor, int id, ProjectStatus outcome, string? reason, string? note, CancellationToken ct = default)
    {
        var p = await Load(actor, id, ct, track: true);
        if (p.Status != ProjectStatus.Open) throw new ProjectException("Proje zaten sonuçlandırılmış.");
        if (outcome == ProjectStatus.Open) throw new ProjectException("Bir sonuç seçin.");
        if (outcome == ProjectStatus.Won && p.Revs.All(r => r.Status != RevStatus.Sent))
            throw new ProjectException("Kabul edilen teklif, gönderilmiş bir Rev olmalı. Önce Rev'i gönderildi olarak işaretleyin.");
        if (outcome != ProjectStatus.Won && string.IsNullOrWhiteSpace(reason)) throw new ProjectException("Bir neden seçin.");

        p.Status = outcome;
        p.OutcomeReason = outcome == ProjectStatus.Won ? null : reason!.Trim();
        p.OutcomeNote = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        p.ClosedAt = clock.GetUtcNow();
        Audit(actor, "project.close", p, outcome + (p.OutcomeReason is null ? "" : " · " + p.OutcomeReason));
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Fixes the project's name or client (a typo, a client that changed its name). Shown everywhere, sent Revs too.</summary>
    public async Task UpdateInfoAsync(Actor actor, int id, string name, string client, CancellationToken ct = default)
    {
        var p = await Load(actor, id, ct, track: true);
        name = (name ?? "").Trim();
        client = (client ?? "").Trim();
        if (name.Length == 0) throw new ProjectException("Proje adını girin.");
        if (client.Length == 0) throw new ProjectException("Müşteriyi girin.");
        if (name.Length > 200 || client.Length > 200) throw new ProjectException("Proje adı ve müşteri en fazla 200 karakter olabilir.");
        if (name == p.Name && client == p.Client) return;
        if (await db.Projects.AnyAsync(x => x.Id != id && x.Name == name && x.Client == client && x.Status == ProjectStatus.Open, ct))
            throw new ProjectException("Bu müşteriyle aynı adda açık bir proje zaten var.");
        Audit(actor, "project.update", p, $"{p.Name} · {p.Client} → {name} · {client}");
        (p.Name, p.Client) = (name, client);
        await db.SaveChangesAsync(ct);
    }

    /// <summary>
    /// Deletes a project opened by mistake: open, and no Rev ever marked as sent (an offer the client received stays).
    /// Everything of it goes (Revs, files, notes, issues); the change log keeps its entries and records the deletion.
    /// </summary>
    public async Task DeleteAsync(Actor actor, int id, CancellationToken ct = default)
    {
        var p = await Load(actor, id, ct, track: true);
        if (p.Status != ProjectStatus.Open) throw new ProjectException("Sonuçlandırılmış proje silinemez; raporlarda yer alır.");
        if (p.Revs.Any(r => r.Status == RevStatus.Sent || r.SentOn is not null) || await db.AuditEntries.AnyAsync(a => a.ProjectId == id && a.Action == "rev.send", ct))
            throw new ProjectException("Müşteriye teklif gönderilmiş bir proje silinemez. Proje yürümüyorsa \"İptal edildi\" olarak sonuçlandırın.");
        db.Projects.Remove(p);
        db.AuditEntries.Add(new AuditEntry { At = clock.GetUtcNow(), UserId = actor.Id, Action = "project.delete", Entity = "Project", EntityId = p.Id, Details = $"{p.Name} · {p.Client}" });
        await db.SaveChangesAsync(ct);
    }

    public async Task ReopenAsync(Actor actor, int id, CancellationToken ct = default)
    {
        var p = await Load(actor, id, ct, track: true);
        if (p.Status == ProjectStatus.Open) return;
        Audit(actor, "project.reopen", p, p.Status.ToString());
        p.Status = ProjectStatus.Open;
        p.OutcomeReason = p.OutcomeNote = null;
        p.ClosedAt = null;
        await db.SaveChangesAsync(ct);
    }

    private async Task<Project> Load(Actor actor, int id, CancellationToken ct, bool track = false)
    {
        var q = db.Projects.Include(p => p.Members).ThenInclude(m => m.User).Include(p => p.Units).ThenInclude(u => u.Unit).Include(p => p.Revs).AsSplitQuery();
        var p = await (track ? q : q.AsNoTracking()).FirstOrDefaultAsync(x => x.Id == id, ct);
        // Not found and not allowed look the same, so project names don't leak.
        if (p is null || (!actor.SeesAll && p.Members.All(m => m.UserId != actor.Id)))
            throw new ProjectException("Proje bulunamadı.", notFound: true);
        return p;
    }

    private async Task ValidatePms(List<int> pmIds, CancellationToken ct)
    {
        if (pmIds.Count == 0) throw new ProjectException("En az bir proje yöneticisi seçin.");
        if (pmIds.Count > MaxPms) throw new ProjectException("Bir projede en fazla iki proje yöneticisi olabilir.");
        var ok = await db.Users.CountAsync(u => pmIds.Contains(u.Id) && u.Active && (u.Roles & UserRoles.ProjectManager) != 0, ct);
        if (ok != pmIds.Count) throw new ProjectException("Seçilen kişi aktif bir proje yöneticisi değil.");
    }

    private static string State(Project p, Rev? latest) => p.Status switch
    {
        ProjectStatus.Won => "won",
        ProjectStatus.Lost => "lost",
        ProjectStatus.Cancelled => "cancelled",
        _ => latest?.Status == RevStatus.Sent ? "them" : "us"
    };

    private static List<PersonRef> Pms(Project p) =>
        p.Members.Select(m => new PersonRef(m.UserId, m.User?.DisplayName ?? "?")).OrderBy(m => m.Name).ToList();

    private static RevSummary Summary(Rev r, Dictionary<int, Domain.Costing.CostResult> costs)
    {
        var c = costs.GetValueOrDefault(r.Id);
        return new RevSummary(r.Id, r.Number, r.Kind, r.Status, r.ReceivedOn, r.ResponseDue, r.SentOn,
            c?.Offer ?? 0, c?.People ?? 0, c?.PersonMonths ?? 0, r.Assumptions.UsdRate, r.Assumptions.ProjectStart, r.Assumptions.DurationMonths);
    }

    private void Audit(Actor actor, string action, Project p, string details) =>
        db.AuditEntries.Add(new AuditEntry { At = clock.GetUtcNow(), UserId = actor.Id, Action = action, Entity = "Project", EntityId = p.Id == 0 ? null : p.Id, Details = details, Project = p });
}
