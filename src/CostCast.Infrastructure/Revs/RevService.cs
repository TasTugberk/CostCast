using System.Security.Cryptography;
using CostCast.Domain.Costing;
using CostCast.Domain.Model;
using CostCast.Infrastructure.AzureDevOps;
using CostCast.Infrastructure.Data;
using CostCast.Infrastructure.Documents;
using CostCast.Infrastructure.Projects;
using Microsoft.EntityFrameworkCore;
using DomainTable = CostCast.Domain.Costing.TitleCostTable;

namespace CostCast.Infrastructure.Revs;

/// <summary>
/// One negotiation round. A draft Rev can be edited; a sent Rev is frozen (contract, cost, title costs, assumptions),
/// but notes and open issues can always be added. A sent Rev can be unlocked only while no newer Rev exists.
/// </summary>
public sealed partial class RevService(CostCastDbContext db, IAzureDevOpsClient azure, TimeProvider clock)
{
    public const long MaxFileBytes = 25L * 1024 * 1024;

    // ---------------------------------------------------------------- read

    public async Task<RevDetail> GetAsync(Actor actor, int projectId, int number, CancellationToken ct = default)
    {
        var (project, rev) = await Load(actor, projectId, number, ct);
        var tables = await Tables(ct);
        var units = await db.Units.AsNoTracking().ToDictionaryAsync(u => u.Id, u => u.Name, ct);
        var pinned = tables.FirstOrDefault(t => t.Id == rev.Assumptions.TitleCostTableId) ?? tables.Last();
        var cost = Calculate(rev, tables, pinned, units);

        TitleCostUpdateDto? update = null;
        var newest = tables.Last();
        // A decision counts only for the table it was made against: a newer table asks again.
        var decided = rev.TitleCostDecisionTableId == newest.Id ? rev.UsesNewTitleCosts : null;
        if (rev.Status == RevStatus.Draft && newest.EffectiveFrom > pinned.EffectiveFrom)
            update = new TitleCostUpdateDto(newest.Id, newest.EffectiveFrom, decided, cost.Offer, Calculate(rev, tables, newest, units).Offer);
        else if (decided == true && rev.Status == RevStatus.Draft)
            update = new TitleCostUpdateDto(pinned.Id, pinned.EffectiveFrom, true, cost.Offer, cost.Offer);

        var latestNumber = project.Revs.Max(r => r.Number);
        var previous = rev.CopiedFromRevId is { } fromId ? await PreviousAsync(fromId, tables, units, ct) : null;
        var users = await db.Users.AsNoTracking().ToDictionaryAsync(u => u.Id, u => u.DisplayName, ct);
        var issues = await db.Issues.AsNoTracking().Where(i => i.ProjectId == projectId).OrderBy(i => i.Done).ThenBy(i => i.Id).ToListAsync(ct);
        var revNumbers = project.Revs.ToDictionary(r => r.Id, r => r.Number);
        var projectUnitIds = await db.Set<ProjectUnit>().AsNoTracking().Where(u => u.ProjectId == project.Id).Select(u => u.UnitId).ToListAsync(ct);

        var dto = new RevDetail(
            rev.Id, project.Id, project.Name, project.Client, project.Status == ProjectStatus.Open, project.AzureDevOpsProject,
            rev.Number, rev.Kind, rev.Status, rev.Reason, rev.ReceivedOn, rev.ResponseDue,
            rev.SentOn, rev.SentById is { } s ? users.GetValueOrDefault(s) : null,
            rev.CopiedFromRevId is { } c ? revNumbers.GetValueOrDefault(c) : null,
            rev.Number == latestNumber, Editable(project, rev), rev.Version,
            new AssumptionsDto(rev.Assumptions.ProjectStart, rev.Assumptions.DurationMonths, rev.Assumptions.PriceDate,
                [.. rev.Assumptions.SalaryRaises.Percents], rev.Assumptions.PriceIncreasePercent, rev.Assumptions.KurumPayiPercent, rev.Assumptions.TolerancePercent,
                rev.Assumptions.UsdRate, rev.Assumptions.UsdRateDate, pinned.Id, pinned.EffectiveFrom, pinned.Currency),
            update, ToDto(cost, rev),
            rev.PersonnelLines.OrderBy(l => l.SortOrder).Select(ToDto).ToList(),
            rev.OtherCostLines.OrderBy(o => o.SortOrder).Select(ToDto).ToList(),
            previous,
            rev.ContractChanges.OrderBy(c => c.Id).Select(c => new ContractChangeDto(c.Id, c.ArticleNo, c.Title, c.Kind, c.Before, c.After, c.ClientComment, c.Impact, c.CostLink)).ToList(),
            rev.Notes.OrderBy(n => n.CreatedAt).Select(n => new NoteDto(n.Id, users.GetValueOrDefault(n.AuthorId, "?"), n.CreatedAt, n.Text, n.PublishState, n.AzureWorkItemId,
                n.AzureWorkItemId is { } w && project.AzureDevOpsProject is { } ap ? azure.WorkItemUrl(ap, w) : null, n.PublishError,
                n.EditedAt, n.AuthorId == actor.Id || actor.SeesAll)).ToList(),
            issues.Select(i => new IssueDto(i.Id, i.Text, i.ArticleNo, i.RevId is { } r ? revNumbers.GetValueOrDefault(r) : null, i.Done)).ToList(),
            rev.Documents.OrderByDescending(d => d.UploadedAt).Select(d => new DocumentDto(d.Id, d.Kind, d.FileName, d.Size, d.UploadedAt, users.GetValueOrDefault(d.UploadedById, "?"), d.Replaced, d.OfferAmount, d.ComparisonNote)).ToList(),
            rev.PaymentPlan.OrderBy(p => p.SortOrder).Select(p => new PaymentItemDto(p.Condition, p.Percent)).ToList(),
            rev.OfferLetter, Checklist(rev, cost, update), project.Revs.Select(r => r.Number).OrderBy(n => n).ToList(), projectUnitIds);
        return dto;
    }

    // ---------------------------------------------------------------- edit (draft only)

    /// <summary>Calculates unsaved lines (live totals while editing). Nothing is stored.</summary>
    public async Task<CostDto> PreviewCostAsync(Actor actor, int projectId, int number, SaveCostRequest req, CancellationToken ct = default)
    {
        var (_, rev) = await Load(actor, projectId, number, ct);
        var tables = await Tables(ct);
        var units = await db.Units.AsNoTracking().ToDictionaryAsync(u => u.Id, u => u.Name, ct);
        var pinned = tables.FirstOrDefault(t => t.Id == rev.Assumptions.TitleCostTableId) ?? tables.Last();
        var dur = rev.Assumptions.DurationMonths;
        // Lines being typed may be incomplete; clamp them so the preview never fails.
        rev.PersonnelLines = (req.Personnel ?? []).Select((l, i) => new PersonnelLine
        {
            Id = l.Id ?? -(i + 1), UnitId = l.UnitId, TitleId = l.TitleId, People = Math.Clamp(l.People, 0, 99),
            StartMonth = Math.Clamp(l.StartMonth, 0, dur - 1), Months = Math.Max(0, l.Months), WorkRatioPercent = Math.Clamp(l.WorkRatioPercent, 0, 100), SortOrder = i
        }).ToList(); // lines with a title that has no cost in the Rev's tables are left out by Calculate
        rev.OtherCostLines = (req.Others ?? []).Select((o, i) => new OtherCostLine
        {
            Id = o.Id ?? -(i + 1), CategoryId = o.CategoryId, Name = o.Name ?? "", Price = Math.Max(0, o.Price), PurchaseMonth = Math.Clamp(o.PurchaseMonth, 0, dur - 1), SortOrder = i
        }).ToList();
        return ToDto(Calculate(rev, tables, pinned, units), rev);
    }

    public async Task SaveCostAsync(Actor actor, int projectId, int number, SaveCostRequest req, CancellationToken ct = default)
    {
        var (project, rev) = await LoadForEdit(actor, projectId, number, req.Version, ct);
        var titles = await db.Titles.AsNoTracking().ToDictionaryAsync(t => t.Id, t => t.Name, ct);
        var unitIds = await db.Units.Select(u => u.Id).ToListAsync(ct);
        var dur = rev.Assumptions.DurationMonths;
        // A title added after the Rev's title-cost table has no cost in it: it can only be used after switching tables.
        var tables = await Tables(ct);
        var pinned = tables.FirstOrDefault(t => t.Id == rev.Assumptions.TitleCostTableId) ?? tables.Last();
        var priced = UsableTables(tables, pinned).SelectMany(t => t.Costs.Keys).ToHashSet();

        foreach (var l in req.Personnel ?? [])
        {
            if (!titles.TryGetValue(l.TitleId, out var titleName)) throw new RevException("Tanımlı olmayan bir unvan seçildi.");
            if (!priced.Contains(l.TitleId))
                throw new RevException($"\"{titleName}\" unvanının bu Rev'in unvan maliyetlerinde ({pinned.EffectiveFrom.ToString("d MMMM yyyy", Domain.Formatting.Tr.Culture)} tablosu) tutarı yok. Rev özetinden güncel unvan maliyetlerine geçin ya da başka bir unvan seçin.");
            if (!unitIds.Contains(l.UnitId)) throw new RevException("Tanımlı olmayan bir birim seçildi.");
            if (l.People is < 1 or > 99) throw new RevException("Kişi sayısı 1 ile 99 arasında olmalı.");
            if (l.StartMonth < 0 || l.StartMonth >= dur) throw new RevException("Başlangıç ayı proje süresinin içinde olmalı.");
            if (l.Months < 1) throw new RevException("Süre en az 1 ay olmalı.");
            if (l.WorkRatioPercent is <= 0 or > 100) throw new RevException("Çalışma oranı %1 ile %100 arasında olmalı.");
        }
        // A passive category is not offered any more, but a line that already has it may keep it.
        var categories = await db.OtherCostCategories.AsNoTracking().ToDictionaryAsync(c => c.Id, ct);
        foreach (var o in req.Others ?? [])
        {
            if (!categories.TryGetValue(o.CategoryId, out var category)) throw new RevException("Her gider kalemi için bir kategori seçin.");
            if (!category.Active && !rev.OtherCostLines.Any(x => x.Id == o.Id && x.CategoryId == o.CategoryId))
                throw new RevException($"\"{category.Name}\" kategorisi artık kullanılmıyor; başka bir kategori seçin.");
            MaxLength((o.Name ?? "").Trim(), 200, "Gider açıklaması");
            MaxLength(o.Hint, 400, "Gider notu");
            if (o.Price < 0) throw new RevException("Fiyat negatif olamaz.");
            if (o.PurchaseMonth < 0 || o.PurchaseMonth >= dur) throw new RevException("Alım ayı proje süresinin içinde olmalı.");
        }

        // Lines keep their ids (saved Pazarlık scenarios refer to them): existing lines are updated in place,
        // new ones added, missing ones removed.
        var personnel = req.Personnel ?? [];
        var others = req.Others ?? [];
        var keepP = personnel.Where(l => l.Id is not null).Select(l => l.Id!.Value).ToHashSet();
        var keepO = others.Where(o => o.Id is not null).Select(o => o.Id!.Value).ToHashSet();
        // A unit added on the Maliyet hesabı page becomes one of the project's units (shown on the project page and lists).
        var projectUnits = await db.Set<ProjectUnit>().Where(u => u.ProjectId == project.Id).Select(u => u.UnitId).ToListAsync(ct);
        foreach (var unitId in personnel.Select(l => l.UnitId).Distinct().Except(projectUnits))
            db.Add(new ProjectUnit { ProjectId = project.Id, UnitId = unitId });
        foreach (var gone in rev.PersonnelLines.Where(l => !keepP.Contains(l.Id)).ToList()) { rev.PersonnelLines.Remove(gone); db.Remove(gone); }
        foreach (var gone in rev.OtherCostLines.Where(o => !keepO.Contains(o.Id)).ToList()) { rev.OtherCostLines.Remove(gone); db.Remove(gone); }
        for (var i = 0; i < personnel.Count; i++)
        {
            var l = personnel[i];
            var line = rev.PersonnelLines.FirstOrDefault(x => x.Id == l.Id);
            if (line is null) rev.PersonnelLines.Add(line = new PersonnelLine { RevId = rev.Id, CopiedFromLineId = l.CopiedFromLineId });
            (line.UnitId, line.TitleId, line.People, line.StartMonth, line.Months, line.WorkRatioPercent, line.SortOrder) =
                (l.UnitId, l.TitleId, l.People, l.StartMonth, l.Months, l.WorkRatioPercent, i);
        }
        for (var i = 0; i < others.Count; i++)
        {
            var o = others[i];
            var line = rev.OtherCostLines.FirstOrDefault(x => x.Id == o.Id);
            if (line is null) rev.OtherCostLines.Add(line = new OtherCostLine { RevId = rev.Id, Name = "", CopiedFromLineId = o.CopiedFromLineId });
            (line.CategoryId, line.Name, line.Hint, line.Price, line.PurchaseMonth, line.SortOrder) =
                (o.CategoryId, (o.Name ?? "").Trim(), string.IsNullOrWhiteSpace(o.Hint) ? null : o.Hint.Trim(), o.Price, o.PurchaseMonth, i);
        }
        Touch(rev);
        await Save(ct);
    }

    public async Task SaveAssumptionsAsync(Actor actor, int projectId, int number, SaveAssumptionsRequest req, CancellationToken ct = default)
    {
        var (_, rev) = await LoadForEdit(actor, projectId, number, req.Version, ct);
        static bool Pct(decimal v) => v >= 0 && v <= 100;
        if (!Pct(req.PriceIncreasePercent) || !Pct(req.KurumPayiPercent) || !Pct(req.TolerancePercent))
            throw new RevException("Oranlar %0 ile %100 arasında olmalı.");
        if (!RaiseSchedule.TryCreate(req.SalaryRaises, out var raises, out var raiseError)) throw new RevException(raiseError);
        if (req.UsdRate <= 0) throw new RevException("Döviz kuru sıfırdan büyük olmalı.");
        var a = rev.Assumptions;
        if (req.DurationMonths is { } d)
        {
            if (d is < 1 or > 120) throw new RevException("Süre 1 ile 120 ay arasında olmalı.");
            if (rev.PersonnelLines.Any(l => l.StartMonth >= d) || rev.OtherCostLines.Any(o => o.PurchaseMonth >= d))
                throw new RevException("Yeni süre, başlangıç ya da alım ayı süre dışında kalan satırlar var; önce o satırları düzeltin.");
            a.DurationMonths = d;
        }
        if (req.ProjectStart is { } ps) a.ProjectStart = new DateOnly(ps.Year, ps.Month, 1);
        if (req.PriceDate is { } pd) a.PriceDate = new DateOnly(pd.Year, pd.Month, 1);
        a.SalaryRaises = raises;
        a.PriceIncreasePercent = req.PriceIncreasePercent;
        a.KurumPayiPercent = req.KurumPayiPercent;
        a.TolerancePercent = req.TolerancePercent;
        a.UsdRate = req.UsdRate;
        a.UsdRateDate = req.UsdRateDate;
        Touch(rev);
        await Save(ct);
    }

    /// <summary>The title-cost banner: use the newer table, or keep the current one (decision is required before sending).</summary>
    public async Task DecideTitleCostsAsync(Actor actor, int projectId, int number, bool useNew, CancellationToken ct = default)
    {
        var (_, rev) = await LoadForEdit(actor, projectId, number, null, ct);
        var newest = await db.TitleCostTables.OrderByDescending(t => t.EffectiveFrom).FirstAsync(ct);
        if (useNew && rev.Assumptions.TitleCostTableId != newest.Id)
        {
            rev.TitleCostBaseTableId = rev.Assumptions.TitleCostTableId;
            rev.Assumptions.TitleCostTableId = newest.Id;
        }
        else if (!useNew && rev.Assumptions.TitleCostTableId == newest.Id && rev.TitleCostBaseTableId is { } kept)
            rev.Assumptions.TitleCostTableId = kept; // back to the costs the Rev had before switching
        rev.UsesNewTitleCosts = useNew;
        rev.TitleCostDecisionTableId = newest.Id;
        Audit(actor, "rev.title-costs", rev, useNew ? "yeni tutarlar " + newest.EffectiveFrom.ToString("yyyy-MM-dd") : "eski tutarlarla devam");
        Touch(rev);
        await Save(ct);
    }

    public async Task<int> AddContractChangeAsync(Actor actor, int projectId, int number, NewContractChange req, CancellationToken ct = default)
    {
        var (_, rev) = await LoadForEdit(actor, projectId, number, null, ct);
        var no = (req.ArticleNo ?? "").Trim();
        if (no.Length == 0) throw new RevException("Madde numarasını girin.");
        MaxLength(no, 20, "Madde numarası");
        MaxLength(req.Title?.Trim(), 200, "Madde başlığı");
        if (string.IsNullOrWhiteSpace(req.After)) throw new RevException("Maddenin yeni metnini girin.");
        var c = new ContractChange
        {
            RevId = rev.Id, ArticleNo = no, Title = req.Title?.Trim(), Kind = ContractChangeKind.AddedManually,
            Before = string.IsNullOrWhiteSpace(req.Before) ? null : req.Before.Trim(), After = req.After.Trim(),
            ClientComment = string.IsNullOrWhiteSpace(req.ClientComment) ? null : req.ClientComment.Trim(), Impact = ChangeImpact.NotEvaluated
        };
        rev.ContractChanges.Add(c);
        Touch(rev);
        await Save(ct);
        return c.Id;
    }

    public async Task SetImpactAsync(Actor actor, int projectId, int number, int changeId, ChangeImpact impact, string? costLink, CancellationToken ct = default)
    {
        var (_, rev) = await LoadForEdit(actor, projectId, number, null, ct);
        var c = rev.ContractChanges.FirstOrDefault(x => x.Id == changeId) ?? throw new RevException("Madde bulunamadı.", 404);
        c.Impact = impact;
        if (costLink is not null) c.CostLink = string.IsNullOrWhiteSpace(costLink) ? null : costLink.Trim();
        Touch(rev);
        await Save(ct);
    }

    public async Task DeleteContractChangeAsync(Actor actor, int projectId, int number, int changeId, CancellationToken ct = default)
    {
        var (_, rev) = await LoadForEdit(actor, projectId, number, null, ct);
        var c = rev.ContractChanges.FirstOrDefault(x => x.Id == changeId) ?? throw new RevException("Madde bulunamadı.", 404);
        if (c.Kind != ContractChangeKind.AddedManually) throw new RevException("Yalnızca elle eklenen maddeler silinebilir.");
        db.Remove(c);
        Touch(rev);
        await Save(ct);
    }

    public async Task SavePaymentPlanAsync(Actor actor, int projectId, int number, List<PaymentItemDto> items, CancellationToken ct = default)
    {
        var (_, rev) = await LoadForEdit(actor, projectId, number, null, ct);
        if (items.Any(i => string.IsNullOrWhiteSpace(i.Condition) || i.Percent <= 0)) throw new RevException("Her ödemenin bir koşulu ve sıfırdan büyük bir oranı olmalı.");
        db.RemoveRange(rev.PaymentPlan);
        rev.PaymentPlan = items.Select((i, n) => new PaymentPlanItem { RevId = rev.Id, Condition = i.Condition.Trim(), Percent = i.Percent, SortOrder = n }).ToList();
        Touch(rev);
        await Save(ct);
    }

    public async Task SaveOfferLetterSettingsAsync(Actor actor, int projectId, int number, OfferLetterSettings s, CancellationToken ct = default)
    {
        var (_, rev) = await LoadForEdit(actor, projectId, number, null, ct);
        if (s.ValidityDays is < 1 or > 365) throw new RevException("Geçerlilik 1 ile 365 gün arasında olmalı.");
        if (s.Intro is not ("contract" or "price" or "spec")) throw new RevException("Giriş paragrafı seçin.");
        MaxLength(s.Signer, 200, "İmzalayan");
        rev.OfferLetter = s;
        Touch(rev);
        await Save(ct);
    }

    // ---------------------------------------------------------------- documents

    public async Task<int> UploadAsync(Actor actor, int projectId, int number, DocumentKind kind, string fileName, string contentType, byte[] content, CancellationToken ct = default)
    {
        // Our contract and backing files are part of the frozen Rev; the client's file may be replaced only in a draft.
        var (_, rev) = await LoadForEdit(actor, projectId, number, null, ct);
        if (content.Length == 0) throw new RevException("Dosya boş.");
        if (content.Length > MaxFileBytes) throw new RevException("Dosya 25 MB'tan büyük olamaz.");
        var ext = Path.GetExtension(fileName).ToLowerInvariant();
        if (kind is DocumentKind.ClientContract or DocumentKind.OurContract or DocumentKind.OfferLetter)
        {
            // Word only (.docx is a zip package: starts with "PK").
            if (ext != ".docx" || content.Length < 4 || content[0] != 'P' || content[1] != 'K')
                throw new RevException(rev.Kind == RevKind.Specification && kind == DocumentKind.ClientContract
                    ? "Şartname için Word (.docx) dosyası yükleyin." : "Yalnızca Word (.docx) dosyası yüklenebilir.");
        }
        else if (ext is not (".pdf" or ".docx" or ".msg" or ".eml" or ".txt"))
            throw new RevException("Dayanak dosyası PDF, Word, e-posta (.msg, .eml) ya da metin olabilir.");

        foreach (var old in rev.Documents.Where(d => d.Kind == kind && !d.Replaced && kind != DocumentKind.BackingFile)) old.Replaced = true;
        decimal? offerAmount = null;
        if (kind == DocumentKind.OfferLetter)
        {
            // A letter edited in Word and uploaded again: it must still carry the current amount (checked by the team; recorded here).
            var current = rev.Documents.Where(d => d.Kind == DocumentKind.OfferLetter).OrderByDescending(d => d.UploadedAt).FirstOrDefault();
            offerAmount = current?.OfferAmount;
        }
        var doc = new Document
        {
            RevId = rev.Id, Kind = kind, FileName = ShortFileName(Path.GetFileName(fileName)), ContentType = string.IsNullOrWhiteSpace(contentType) || contentType.Length > 120 ? "application/octet-stream" : contentType,
            Size = content.Length, Sha256 = Convert.ToHexString(SHA256.HashData(content)).ToLowerInvariant(), Content = new DocumentContent { Bytes = content },
            UploadedAt = clock.GetUtcNow(), UploadedById = actor.Id, OfferAmount = offerAmount
        };
        rev.Documents.Add(doc);
        if (kind == DocumentKind.ClientContract && rev.Kind == RevKind.Contract && rev.CopiedFromRevId is { } prevId)
            doc.ComparisonNote = await CompareContractAsync(rev, prevId, content, ct);
        Audit(actor, "rev.upload", rev, kind + " · " + doc.FileName);
        Touch(rev);
        await Save(ct);
        return doc.Id;
    }

    /// <summary>
    /// Compares the client's new contract with what we sent in the previous Rev (our contract, or the client's previous
    /// file when ours is missing) and fills the changed-article list. Articles entered by hand stay; the cost assessment
    /// of an article whose text did not change since the last comparison is kept.
    /// </summary>
    private async Task<string> CompareContractAsync(Rev rev, int prevRevId, byte[] content, CancellationToken ct)
    {
        var prev = await db.Documents.AsNoTracking()
            .Where(d => d.RevId == prevRevId && !d.Replaced && (d.Kind == DocumentKind.OurContract || d.Kind == DocumentKind.ClientContract))
            .OrderBy(d => d.Kind == DocumentKind.OurContract ? 0 : 1).FirstOrDefaultAsync(ct);
        var prevNo = await db.Revs.AsNoTracking().Where(r => r.Id == prevRevId).Select(r => r.Number).FirstAsync(ct);
        if (prev is null) return $"Rev.{prevNo}'{Domain.Formatting.TurkishSuffix.Locative(prevNo)} karşılaştırılacak sözleşme yok; değişen maddeleri elle ekleyin.";
        var prevBytes = await db.Set<DocumentContent>().AsNoTracking().Where(c => c.DocumentId == prev.Id).Select(c => c.Bytes).FirstAsync(ct);
        var withWhat = $"Rev.{prevNo}'{Domain.Formatting.TurkishSuffix.Locative(prevNo)}ki {(prev.Kind == DocumentKind.OurContract ? "bizim sözleşmemizle" : "müşterinin sözleşmesiyle")}";

        List<Article> before, after;
        try { (before, after) = (ContractText.Extract(prevBytes), ContractText.Extract(content)); }
        catch (Exception) { return $"Dosya okunamadı; {withWhat} karşılaştırılamadı. Değişen maddeleri elle ekleyin."; }
        if (before.Count < 2 || after.Count < 2)
            return $"Maddeler otomatik bulunamadı ({withWhat} karşılaştırılamadı). Değişen maddeleri elle ekleyin.";

        var changes = ContractComparer.Compare(before, after);
        var old = rev.ContractChanges.Where(c => c.Kind != ContractChangeKind.AddedManually).ToList();
        foreach (var c in old) { rev.ContractChanges.Remove(c); db.Remove(c); }
        foreach (var x in changes)
        {
            var kept = old.FirstOrDefault(o => o.ArticleNo == x.No && o.After == x.After && o.Before == x.Before);
            rev.ContractChanges.Add(new ContractChange
            {
                RevId = rev.Id, ArticleNo = x.No.Length > 20 ? x.No[..20] : x.No, Title = x.Title is { Length: > 200 } t ? t[..200] : x.Title,
                Kind = x.Kind switch { ArticleChangeKind.Added => ContractChangeKind.Added, ArticleChangeKind.Removed => ContractChangeKind.Removed, _ => ContractChangeKind.Changed },
                Before = x.Before, After = x.After, Impact = kept?.Impact ?? ChangeImpact.NotEvaluated, CostLink = kept?.CostLink
            });
        }
        if (changes.Count == 0) return $"{withWhat[..1].ToUpper(Domain.Formatting.Tr.Culture)}{withWhat[1..]} karşılaştırıldı: madde farkı yok ({after.Count} madde).";
        var parts = new[]
        {
            (changes.Count(c => c.Kind == ArticleChangeKind.Changed), "değişti"),
            (changes.Count(c => c.Kind == ArticleChangeKind.Added), "yeni"),
            (changes.Count(c => c.Kind == ArticleChangeKind.Removed), "çıkarıldı")
        }.Where(p => p.Item1 > 0).Select(p => $"{p.Item1} {p.Item2}");
        return $"{withWhat[..1].ToUpper(Domain.Formatting.Tr.Culture)}{withWhat[1..]} karşılaştırıldı: {string.Join(", ", parts)}.";
    }

    public async Task<(Document Meta, byte[] Bytes)> DownloadAsync(Actor actor, int projectId, int number, int documentId, CancellationToken ct = default)
    {
        var (_, rev) = await Load(actor, projectId, number, ct);
        var doc = rev.Documents.FirstOrDefault(d => d.Id == documentId) ?? throw new RevException("Dosya bulunamadı.", 404);
        var bytes = await db.Set<DocumentContent>().AsNoTracking().Where(c => c.DocumentId == documentId).Select(c => c.Bytes).FirstAsync(ct);
        return (doc, bytes);
    }

    public async Task RemoveDocumentAsync(Actor actor, int projectId, int number, int documentId, CancellationToken ct = default)
    {
        var (_, rev) = await LoadForEdit(actor, projectId, number, null, ct);
        var doc = rev.Documents.FirstOrDefault(d => d.Id == documentId) ?? throw new RevException("Dosya bulunamadı.", 404);
        if (doc.Kind == DocumentKind.ClientContract) throw new RevException("Müşterinin dosyası silinmez; düzeltilmiş dosya geldiyse yenisini yükleyin.");
        db.Remove(doc);
        Audit(actor, "rev.remove-file", rev, doc.Kind + " · " + doc.FileName);
        Touch(rev);
        await Save(ct);
    }

    // ---------------------------------------------------------------- notes and issues (also on sent Revs)

    public async Task<int> AddNoteAsync(Actor actor, int projectId, int number, string text, bool publish, CancellationToken ct = default)
    {
        var (project, rev) = await Load(actor, projectId, number, ct, track: true);
        if (string.IsNullOrWhiteSpace(text)) throw new RevException("Not boş olamaz.");
        var note = new Note
        {
            RevId = rev.Id, AuthorId = actor.Id, CreatedAt = clock.GetUtcNow(), Text = text.Trim(),
            // Published by the background publisher once the project is linked to an Azure DevOps project.
            // With Azure DevOps off the note only stays in CostCast.
            PublishState = publish && azure.Available ? PublishState.Pending : PublishState.NotRequested
        };
        rev.Notes.Add(note);
        await Save(ct);
        return note.Id;
    }

    /// <summary>Fixes a note's text: its author, or a team lead / admin. A task already published to Azure DevOps keeps the old text.</summary>
    public async Task UpdateNoteAsync(Actor actor, int projectId, int number, int noteId, string text, CancellationToken ct = default)
    {
        var (_, rev) = await Load(actor, projectId, number, ct, track: true);
        var note = OwnNote(actor, rev, noteId);
        if (string.IsNullOrWhiteSpace(text)) throw new RevException("Not boş olamaz.");
        if (note.Text == text.Trim()) return;
        Audit(actor, "rev.note-edit", rev, Short(note.Text));
        note.Text = text.Trim();
        note.EditedAt = clock.GetUtcNow();
        await Save(ct);
    }

    /// <summary>Deletes a note: its author, or a team lead / admin. The change log keeps its beginning.</summary>
    public async Task DeleteNoteAsync(Actor actor, int projectId, int number, int noteId, CancellationToken ct = default)
    {
        var (_, rev) = await Load(actor, projectId, number, ct, track: true);
        var note = OwnNote(actor, rev, noteId);
        Audit(actor, "rev.note-delete", rev, Short(note.Text));
        db.Remove(note);
        await Save(ct);
    }

    private static Note OwnNote(Actor actor, Rev rev, int noteId)
    {
        var note = rev.Notes.FirstOrDefault(n => n.Id == noteId) ?? throw new RevException("Not bulunamadı.", 404);
        if (note.AuthorId != actor.Id && !actor.SeesAll) throw new RevException("Notu yalnızca yazan kişi ya da bir takım lideri değiştirebilir.", 403);
        return note;
    }

    private static string Short(string s) => s.Length <= 80 ? s : s[..80].TrimEnd() + "…";

    public async Task<int> AddIssueAsync(Actor actor, int projectId, int number, string text, string? articleNo, CancellationToken ct = default)
    {
        var (project, rev) = await Load(actor, projectId, number, ct);
        if (string.IsNullOrWhiteSpace(text)) throw new RevException("Konu boş olamaz.");
        MaxLength(articleNo?.Trim(), 20, "Madde numarası");
        var issue = new Issue { ProjectId = project.Id, RevId = rev.Id, ArticleNo = string.IsNullOrWhiteSpace(articleNo) ? null : articleNo.Trim(), Text = text.Trim(), CreatedAt = clock.GetUtcNow() };
        db.Issues.Add(issue);
        await Save(ct);
        return issue.Id;
    }

    public async Task SetIssueDoneAsync(Actor actor, int projectId, int issueId, bool done, CancellationToken ct = default)
    {
        var issue = await Issue(actor, projectId, issueId, ct);
        issue.Done = done;
        await Save(ct);
    }

    /// <summary>Fixes an open issue's text and the article it is about (null: none).</summary>
    public async Task UpdateIssueAsync(Actor actor, int projectId, int issueId, string text, string? articleNo, CancellationToken ct = default)
    {
        var issue = await Issue(actor, projectId, issueId, ct);
        if (string.IsNullOrWhiteSpace(text)) throw new RevException("Konu boş olamaz.");
        MaxLength(articleNo?.Trim(), 20, "Madde numarası");
        issue.Text = text.Trim();
        issue.ArticleNo = string.IsNullOrWhiteSpace(articleNo) ? null : articleNo.Trim();
        await Save(ct);
    }

    public async Task DeleteIssueAsync(Actor actor, int projectId, int issueId, CancellationToken ct = default)
    {
        var issue = await Issue(actor, projectId, issueId, ct);
        db.Issues.Remove(issue);
        await Save(ct);
    }

    private async Task<Issue> Issue(Actor actor, int projectId, int issueId, CancellationToken ct)
    {
        var project = await Project(actor, projectId, ct);
        return await db.Issues.FirstOrDefaultAsync(i => i.Id == issueId && i.ProjectId == project.Id, ct) ?? throw new RevException("Konu bulunamadı.", 404);
    }

    /// <summary>
    /// Fixes what was entered when the Rev was opened: the client's request (price-only Revs) and the reply date the client
    /// expects. Draft Revs only; a sent Rev keeps what it was sent with.
    /// </summary>
    public async Task UpdateRevInfoAsync(Actor actor, int projectId, int number, string? reason, DateOnly? responseDue, CancellationToken ct = default)
    {
        var (_, rev) = await LoadForEdit(actor, projectId, number, null, ct);
        if (rev.Kind == RevKind.PriceOnly)
        {
            if (string.IsNullOrWhiteSpace(reason)) throw new RevException("Müşterinin ne istediğini yazın.");
            MaxLength(reason.Trim(), 2000, "Müşterinin isteği");
        }
        var received = rev.ReceivedOn ?? DateOnly.FromDateTime(rev.CreatedAt.Date);
        // Only a date being changed is checked: a Rev saved with an earlier date can still have its request corrected.
        if (responseDue is { } due && due != rev.ResponseDue && due < received)
            throw new RevException($"Son yanıt tarihi, müşteriden geliş tarihinden ({received.ToString("d MMMM yyyy", Domain.Formatting.Tr.Culture)}) önce olamaz.");
        var newReason = rev.Kind == RevKind.PriceOnly ? reason!.Trim() : rev.Reason;
        if (newReason == rev.Reason && responseDue == rev.ResponseDue) return;
        Audit(actor, "rev.info", rev, $"Rev.{rev.Number}" + (newReason != rev.Reason ? " · " + Short(newReason ?? "") : "")
            + (responseDue != rev.ResponseDue ? " · son yanıt " + (responseDue?.ToString("yyyy-MM-dd") ?? "yok") : ""));
        (rev.Reason, rev.ResponseDue) = (newReason, responseDue);
        Touch(rev);
        await Save(ct);
    }

    // ---------------------------------------------------------------- lifecycle

    /// <param name="version">The version the user was looking at: the Rev is frozen exactly as they checked it.</param>
    public async Task SendAsync(Actor actor, int projectId, int number, DateOnly sentOn, uint? version = null, CancellationToken ct = default)
    {
        var detail = await GetAsync(actor, projectId, number, ct);
        if (!detail.Editable) throw new RevException("Bu Rev zaten gönderildi ya da proje sonuçlandırıldı.", 409);
        if (version is { } v && v != detail.Version)
            throw new RevException("Bu Rev'i siz bakarken başka biri değiştirdi. Sayfayı yenileyip kontrol edin, sonra gönderin.", 409);
        var missing = detail.Checklist.Where(s => !s.Done).Select(s => s.Label).ToList();
        if (missing.Count > 0) throw new RevException("Önce tamamlayın: " + string.Join(", ", missing) + ".");
        // Freeze the state that was checked: a change after the check makes the save fail instead of being sent.
        var (_, rev) = await LoadForEdit(actor, projectId, number, detail.Version, ct);
        rev.Status = RevStatus.Sent;
        rev.SentOn = sentOn;
        rev.SentById = actor.Id;
        Audit(actor, "rev.send", rev, "Rev." + rev.Number + " · " + sentOn.ToString("yyyy-MM-dd"));
        await Save(ct);
    }

    public async Task UnlockAsync(Actor actor, int projectId, int number, string reason, CancellationToken ct = default)
    {
        var (project, rev) = await Load(actor, projectId, number, ct, track: true);
        if (string.IsNullOrWhiteSpace(reason)) throw new RevException("Kilidi neden açtığınızı yazın.");
        if (rev.Status != RevStatus.Sent) throw new RevException("Bu Rev zaten taslak.");
        if (project.Revs.Any(r => r.Number > rev.Number)) throw new RevException("Daha yeni bir Rev açıldığı için bu Rev'in kilidi açılamaz.", 409);
        if (project.Status != ProjectStatus.Open) throw new RevException("Proje sonuçlandırılmış; önce sonucu geri alın.", 409);
        rev.Status = RevStatus.Draft;
        rev.SentOn = null;
        rev.SentById = null;
        rev.Notes.Add(new Note { RevId = rev.Id, AuthorId = actor.Id, CreatedAt = clock.GetUtcNow(), Text = "Kilit açıldı: " + reason.Trim(), PublishState = PublishState.NotRequested });
        Audit(actor, "rev.unlock", rev, reason.Trim());
        await Save(ct);
    }

    /// <summary>
    /// Deletes the latest Rev while it is a draft (opened by mistake, or the client withdrew the request); the project goes
    /// back to the Rev before it, which was sent. Rev.0 is not deleted: the project itself is. Open issues raised in it
    /// move to the Rev before it; the change log keeps a line.
    /// </summary>
    public async Task DeleteLatestDraftAsync(Actor actor, int projectId, int number, CancellationToken ct = default)
    {
        var (project, rev) = await LoadForEdit(actor, projectId, number, null, ct);
        if (rev.Number == 0) throw new RevException("Rev.0 silinmez; proje yanlışlıkla açıldıysa proje sayfasından projeyi silin.");
        if (project.Revs.Any(r => r.Number > rev.Number)) throw new RevException("Yalnızca en son Rev silinebilir.", 409);
        var before = project.Revs.Where(r => r.Number < rev.Number).OrderByDescending(r => r.Number).First();
        foreach (var i in await db.Issues.Where(i => i.RevId == rev.Id).ToListAsync(ct)) i.RevId = before.Id;
        db.Revs.Remove(rev);
        Audit(actor, "rev.delete", rev, $"Rev.{rev.Number} · " + (rev.Kind == RevKind.PriceOnly ? Short(rev.Reason ?? "") : rev.Kind.ToString()));
        await Save(ct);
    }

    /// <summary>Opens the next Rev, copied from a sent Rev. Only when the latest Rev has been sent.</summary>
    public async Task<int> OpenNextAsync(Actor actor, int projectId, NewRevRequest req, CancellationToken ct = default)
    {
        var project = await Project(actor, projectId, ct, track: true);
        if (project.Status != ProjectStatus.Open) throw new RevException("Proje sonuçlandırılmış.", 409);
        var latest = project.Revs.OrderByDescending(r => r.Number).First();
        if (latest.Status != RevStatus.Sent)
            throw new RevException($"Rev.{latest.Number} henüz gönderilmedi. Müşteri düzeltilmiş dosya gönderdiyse Rev.{latest.Number} içinde dosyayı değiştirin.", 409);
        if (req.Kind == RevKind.PriceOnly && string.IsNullOrWhiteSpace(req.Reason)) throw new RevException("Müşterinin ne istediğini yazın.");
        MaxLength(req.Reason?.Trim(), 2000, "Müşterinin isteği");
        var today = DateOnly.FromDateTime(clock.GetLocalNow().DateTime);
        if (req.ResponseDue is { } due && due < today) throw new RevException("Son yanıt tarihi bugünden önce olamaz.");
        if (req.Kind == RevKind.Specification) throw new RevException("Şartname yalnızca ilk teklifte kullanılır.");

        var baseRev = await db.Revs.Include(r => r.PersonnelLines).Include(r => r.OtherCostLines).Include(r => r.PaymentPlan).AsSplitQuery()
            .FirstOrDefaultAsync(r => r.ProjectId == project.Id && r.Number == req.BaseNumber, ct) ?? throw new RevException("Kopyalanacak Rev bulunamadı.");
        var newest = await db.TitleCostTables.OrderByDescending(t => t.EffectiveFrom).FirstAsync(ct);
        var settings = await db.Settings.SingleAsync(ct);
        var now = clock.GetUtcNow();
        var a = baseRev.Assumptions;
        var useNew = req.UseCurrentTitleCosts && newest.Id != a.TitleCostTableId;

        var rev = new Rev
        {
            ProjectId = project.Id, Number = latest.Number + 1, Kind = req.Kind, Status = RevStatus.Draft,
            Reason = string.IsNullOrWhiteSpace(req.Reason) ? null : req.Reason.Trim(),
            ReceivedOn = DateOnly.FromDateTime(clock.GetLocalNow().DateTime), ResponseDue = req.ResponseDue,
            CopiedFromRevId = baseRev.Id, CreatedAt = now, CreatedById = actor.Id,
            // The choice made when opening counts as the title-cost decision.
            UsesNewTitleCosts = newest.Id != a.TitleCostTableId ? useNew : null,
            TitleCostDecisionTableId = newest.Id != a.TitleCostTableId ? newest.Id : null,
            TitleCostBaseTableId = useNew ? a.TitleCostTableId : null,
            Assumptions = new RevAssumptions
            {
                ProjectStart = a.ProjectStart, DurationMonths = a.DurationMonths, PriceDate = a.PriceDate,
                SalaryRaises = a.SalaryRaises, PriceIncreasePercent = a.PriceIncreasePercent,
                KurumPayiPercent = a.KurumPayiPercent, TolerancePercent = a.TolerancePercent,
                UsdRate = settings.UsdRate, UsdRateDate = settings.UsdRateDate,
                TitleCostTableId = useNew ? newest.Id : a.TitleCostTableId
            },
            PersonnelLines = baseRev.PersonnelLines.OrderBy(l => l.SortOrder).Select(l => new PersonnelLine
            {
                UnitId = l.UnitId, TitleId = l.TitleId, People = l.People, StartMonth = l.StartMonth, Months = l.Months,
                WorkRatioPercent = l.WorkRatioPercent, SortOrder = l.SortOrder, CopiedFromLineId = l.Id
            }).ToList(),
            OtherCostLines = baseRev.OtherCostLines.OrderBy(o => o.SortOrder).Select(o => new OtherCostLine
            {
                CategoryId = o.CategoryId, Name = o.Name, Hint = o.Hint, Price = o.Price, PurchaseMonth = o.PurchaseMonth, SortOrder = o.SortOrder, CopiedFromLineId = o.Id
            }).ToList(),
            PaymentPlan = baseRev.PaymentPlan.OrderBy(p => p.SortOrder).Select(p => new PaymentPlanItem { Condition = p.Condition, Percent = p.Percent, SortOrder = p.SortOrder }).ToList(),
            OfferLetter = baseRev.OfferLetter.Clone(req.Kind == RevKind.PriceOnly ? "price" : "contract")
        };
        var detail = $"Rev.{rev.Number} · {req.Kind} · Rev.{baseRev.Number}'{Domain.Formatting.TurkishSuffix.Locative(baseRev.Number)}n";
        if (req.ScenarioId is { } sid)
        {
            // Start from a Pazarlık scenario of the base Rev: new lines point at the base lines the scenario names.
            var scenario = await db.Set<Scenario>().AsNoTracking().FirstOrDefaultAsync(s => s.Id == sid && s.RevId == baseRev.Id, ct)
                ?? throw new RevException("Senaryo bulunamadı.", 404);
            var ctx = await ScenarioContext(baseRev, ct);
            var (lines, _) = ctx.Calculate(scenario.Changes);
            ApplyLines(rev, lines, l => l.CopiedFromLineId!.Value, o => o.CopiedFromLineId!.Value);
            detail += $" · senaryo: {ctx.Describe(scenario.Changes, baseRev.Number)}";
            rev.Notes.Add(new Note
            {
                AuthorId = actor.Id, CreatedAt = now, PublishState = PublishState.NotRequested,
                Text = $"Rev.{baseRev.Number} pazarlık senaryosuyla açıldı: {ctx.Describe(scenario.Changes, baseRev.Number)}" + (scenario.Note.Length > 0 ? $" ({scenario.Note})" : "")
            });
        }
        project.Revs.Add(rev);
        Audit(actor, "rev.open", rev, detail);
        await Save(ct);
        return rev.Number;
    }

    // ---------------------------------------------------------------- offer letter

    /// <summary>What the offer letter will say with the current numbers and settings (used for the on-screen preview).</summary>
    public async Task<OfferLetterContent> PreviewOfferLetterAsync(Actor actor, int projectId, int number, CancellationToken ct = default) =>
        Compose(await GetAsync(actor, projectId, number, ct));

    /// <summary>Creates the Word offer letter. It records the amount it was made with, so it shows as stale when the cost changes.</summary>
    public async Task<int> GenerateOfferLetterAsync(Actor actor, int projectId, int number, CancellationToken ct = default)
    {
        var detail = await GetAsync(actor, projectId, number, ct);
        if (!detail.Editable) throw new RevException("Bu Rev gönderildi ve donduruldu; teklif belgesi değiştirilemez.", 409);
        if (detail.Cost.People == 0) throw new RevException("Önce maliyet hesabını girin.");
        var paySum = detail.PaymentPlan.Sum(p => p.Percent);
        if (detail.OfferLetter.ShowPaymentPlan && paySum != 100)
            throw new RevException($"Ödeme planının toplamı %100 olmalı (şu an %{paySum:0.##}).");

        var content = Compose(detail);
        var bytes = OfferLetterDocx.Build(content);
        var (_, rev) = await LoadForEdit(actor, projectId, number, null, ct);
        foreach (var old in rev.Documents.Where(d => d.Kind == DocumentKind.OfferLetter && !d.Replaced)) old.Replaced = true;
        var doc = new Document
        {
            RevId = rev.Id, Kind = DocumentKind.OfferLetter, FileName = $"Teklif_{content.Number}.docx",
            ContentType = "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
            Size = bytes.Length, Sha256 = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant(), Content = new DocumentContent { Bytes = bytes },
            OfferAmount = content.Total, UploadedAt = clock.GetUtcNow(), UploadedById = actor.Id
        };
        rev.Documents.Add(doc);
        Audit(actor, "rev.offer-letter", rev, content.Number + " · " + Domain.Formatting.Tr.Usd(content.Total));
        Touch(rev);
        await Save(ct);
        return doc.Id;
    }

    private OfferLetterContent Compose(RevDetail d) => OfferLetterComposer.Compose(
        d.ProjectId, d.ProjectName, d.Client, d.Number, d.Kind, d.ReceivedOn, DateOnly.FromDateTime(clock.GetLocalNow().DateTime),
        d.Assumptions.ProjectStart, d.Assumptions.DurationMonths,
        d.Cost.Units.Select(u => (u.Unit, u.Cost, u.PersonMonths)).ToList(), d.Cost.Other,
        d.Assumptions.KurumPayiPercent, d.Assumptions.TolerancePercent, d.Cost.Offer,
        d.PaymentPlan.Select(p => (p.Condition, p.Percent)).ToList(), d.OfferLetter);

    // ---------------------------------------------------------------- helpers

    private static bool Editable(Project p, Rev r) => p.Status == ProjectStatus.Open && r.Status == RevStatus.Draft;

    private static List<ChecklistStep> Checklist(Rev rev, CostResult cost, TitleCostUpdateDto? update)
    {
        var steps = new List<ChecklistStep>();
        var client = rev.Documents.FirstOrDefault(d => d.Kind == DocumentKind.ClientContract && !d.Replaced);
        if (rev.Kind == RevKind.PriceOnly)
            steps.Add(new("request", "Müşterinin isteği yazıldı", !string.IsNullOrWhiteSpace(rev.Reason), rev.Reason ?? "yazılmadı"));
        else
            steps.Add(new("client-file", rev.Kind == RevKind.Specification ? "Müşterinin şartnamesi yüklendi" : "Müşterinin sözleşmesi yüklendi",
                client is not null, client?.FileName ?? ".docx yükleyin"));

        if ((rev.Kind == RevKind.Contract && rev.Number > 0) || rev.ContractChanges.Count > 0)
        {
            var total = rev.ContractChanges.Count;
            var done = rev.ContractChanges.Count(c => c.Impact.IsDecided());
            var unknown = rev.ContractChanges.Count(c => c.Impact == ChangeImpact.Unknown);
            steps.Add(new("articles", "Değişen maddeler değerlendirildi", done == total,
                total == 0 ? "değişen madde yok" : $"{done}/{total} madde" + (unknown > 0 ? $" · {unknown} henüz bilinmiyor" : "")));
        }

        steps.Add(new("cost", "Maliyet hesabı girildi", cost.People > 0, cost.People > 0 ? $"{cost.People} kişi · {cost.PersonMonths:0.#} adam-ay" : "personel ekleyin"));

        if (update is not null)
            steps.Add(new("title-costs", "Unvan maliyetleri kararı verildi", update.Decided is not null,
                update.Decided switch { true => "Yeni tutarlar kullanılıyor", false => "Eski tutarlarla devam", null => "Karar bekliyor" }));

        if (rev.Kind == RevKind.Contract)
        {
            var ours = rev.Documents.FirstOrDefault(d => d.Kind == DocumentKind.OurContract && !d.Replaced);
            steps.Add(new("our-contract", "Bizim sözleşmemiz yüklendi", ours is not null, ours?.FileName ?? ".docx yükleyin"));
        }

        var offerDoc = rev.Documents.Where(d => d.Kind == DocumentKind.OfferLetter && !d.Replaced).OrderByDescending(d => d.UploadedAt).FirstOrDefault();
        var current = offerDoc?.OfferAmount is { } amt && Math.Round(amt) == Math.Round(cost.Offer);
        steps.Add(new("offer-letter", "Teklif belgesi güncel", current,
            offerDoc is null ? "Teklif belgesi sekmesinde oluşturun" : current ? offerDoc.FileName : "Belgede eski tutar var"));
        return steps;
    }

    private async Task<PreviousRevDto?> PreviousAsync(int revId, List<TitleCostTableRef> tables, Dictionary<int, string> units, CancellationToken ct)
    {
        var prev = await db.Revs.AsNoTracking().Include(r => r.PersonnelLines).Include(r => r.OtherCostLines).AsSplitQuery().FirstOrDefaultAsync(r => r.Id == revId, ct);
        if (prev is null) return null;
        var pinned = tables.FirstOrDefault(t => t.Id == prev.Assumptions.TitleCostTableId) ?? tables.Last();
        return new PreviousRevDto(prev.Number, Calculate(prev, tables, pinned, units).Offer,
            prev.PersonnelLines.OrderBy(l => l.SortOrder).Select(ToDto).ToList(), prev.OtherCostLines.OrderBy(o => o.SortOrder).Select(ToDto).ToList());
    }

    private async Task<List<TitleCostTableRef>> Tables(CancellationToken ct) =>
        (await db.TitleCostTables.AsNoTracking().Include(t => t.Entries).OrderBy(t => t.EffectiveFrom).ToListAsync(ct))
            .Select(t => new TitleCostTableRef(t.Id, t.EffectiveFrom, t.Entries.ToDictionary(e => e.TitleId, e => e.MonthlyCost), t.Currency)).ToList();

    /// <summary>The tables a Rev may use: its pinned table and the ones before it.</summary>
    private static List<TitleCostTableRef> UsableTables(List<TitleCostTableRef> tables, TitleCostTableRef pinned) =>
        tables.Where(t => t.EffectiveFrom <= pinned.EffectiveFrom).ToList();

    private static CostResult Calculate(Rev rev, List<TitleCostTableRef> tables, TitleCostTableRef pinned, Dictionary<int, string> units)
    {
        var usable = tables.Where(t => t.EffectiveFrom <= pinned.EffectiveFrom).Select(t => t.ForRev(rev.Assumptions.UsdRate)).ToList();
        return CostEngine.Calculate(RevCalculator.ToAssumptions(rev.Assumptions, usable),
            rev.PersonnelLines.OrderBy(l => l.SortOrder).Select(l => RevCalculator.Row(l, units, usable)),
            rev.OtherCostLines.OrderBy(o => o.SortOrder).Select(o => new OtherCost(o.Name, o.Price, o.PurchaseMonth, o.CategoryId)));
    }

    private static CostDto ToDto(CostResult c, Rev rev)
    {
        var lines = rev.PersonnelLines.OrderBy(l => l.SortOrder).ToList();
        var others = rev.OtherCostLines.OrderBy(o => o.SortOrder).ToList();
        return new CostDto(c.Personnel, c.Other, c.Cost, c.KurumPayi, c.Tolerance, c.Offer, c.People, c.PersonMonths,
            c.Units.Select(u => new UnitCostDto(u.Unit, u.Cost, u.PersonMonths, u.People)).ToList(),
            c.Rows.Select((r, i) => new RowCostDto(lines[i].Id, r.Cost, r.PersonMonths, r.FirstMonth?.ToString(), r.LastMonth?.ToString(), r.RunsPastProjectEnd)).ToList(),
            c.Others.Select((o, i) => new OtherCostResultDto(others[i].Id, o.Cost, o.PurchaseMonth.ToString())).ToList(),
            c.Months.Select(m => new MonthDto(m.Month.ToString(), m.Personnel, m.Other)).ToList(),
            c.Categories.Select(x => new CategoryCostDto(x.CategoryId, x.Cost)).ToList());
    }

    private static PersonnelLineDto ToDto(PersonnelLine l) => new(l.Id, l.UnitId, l.TitleId, l.People, l.StartMonth, l.Months, l.WorkRatioPercent, l.CopiedFromLineId);
    private static OtherCostLineDto ToDto(OtherCostLine o) => new(o.Id, o.Name, o.Hint, o.Price, o.PurchaseMonth, o.CopiedFromLineId, o.CategoryId);

    private async Task<Project> Project(Actor actor, int projectId, CancellationToken ct, bool track = false)
    {
        var q = db.Projects.Include(p => p.Members).Include(p => p.Revs);
        var p = await (track ? q : q.AsNoTracking()).FirstOrDefaultAsync(x => x.Id == projectId, ct);
        if (p is null || (!actor.SeesAll && p.Members.All(m => m.UserId != actor.Id))) throw new RevException("Proje bulunamadı.", 404);
        return p;
    }

    private async Task<(Project, Rev)> Load(Actor actor, int projectId, int number, CancellationToken ct, bool track = false)
    {
        var project = await Project(actor, projectId, ct);
        var q = db.Revs.Include(r => r.PersonnelLines).Include(r => r.OtherCostLines).Include(r => r.ContractChanges)
            .Include(r => r.Notes).Include(r => r.PaymentPlan)
            .Include(r => r.Documents) // metadata only; bytes are in DocumentContents
            .AsSplitQuery();
        var rev = await (track ? q : q.AsNoTracking()).FirstOrDefaultAsync(r => r.ProjectId == projectId && r.Number == number, ct)
            ?? throw new RevException("Rev bulunamadı.", 404);
        return (project, rev);
    }

    private async Task<(Project, Rev)> LoadForEdit(Actor actor, int projectId, int number, uint? version, CancellationToken ct)
    {
        var (project, rev) = await Load(actor, projectId, number, ct, track: true);
        if (project.Status != ProjectStatus.Open) throw new RevException("Proje sonuçlandırılmış; değişiklik için önce sonucu geri alın.", 409);
        if (rev.Status == RevStatus.Sent)
            throw new RevException($"Rev.{rev.Number} gönderildi ve donduruldu. Değişiklik için yeni Rev açın ya da (daha yeni Rev yoksa) kilidi açın.", 409);
        // Optimistic concurrency: the version the page loaded must still be current.
        if (version is { } v) db.Entry(rev).Property(r => r.Version).OriginalValue = v;
        return (project, rev);
    }

    private void Touch(Rev rev) => db.Entry(rev).State = db.Entry(rev).State == EntityState.Unchanged ? EntityState.Modified : db.Entry(rev).State;

    private static void MaxLength(string? value, int max, string label)
    {
        if (value is not null && value.Length > max) throw new RevException($"{label} en fazla {max} karakter olabilir.");
    }

    /// <summary>File names are kept up to 260 characters, shortening the name but keeping the extension.</summary>
    private static string ShortFileName(string name)
    {
        if (name.Length <= 260) return name;
        var ext = Path.GetExtension(name);
        return name[..(260 - ext.Length)] + ext;
    }

    private async Task Save(CancellationToken ct)
    {
        try { await db.SaveChangesAsync(ct); }
        // Safety net for limits the checks above don't cover, and for two people doing the same thing at once.
        catch (DbUpdateException ex) when (ex.InnerException is Npgsql.PostgresException { SqlState: "22001" })
        {
            throw new RevException("Girilen metinlerden biri izin verilen uzunluğu aşıyor; kısaltıp tekrar deneyin.");
        }
        catch (DbUpdateException ex) when (ex.InnerException is Npgsql.PostgresException { SqlState: "23505" })
        {
            throw new RevException("Bu işlem az önce başka biri tarafından yapıldı. Sayfayı yenileyin.", 409);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new RevException("Bu Rev'i az önce başka biri değiştirdi. Sayfayı yenileyip değişikliğinizi tekrar yapın.", 409);
        }
    }

    private void Audit(Actor actor, string action, Rev rev, string details) =>
        db.AuditEntries.Add(new AuditEntry { At = clock.GetUtcNow(), UserId = actor.Id, Action = action, Entity = "Rev", EntityId = rev.Id == 0 ? null : rev.Id, Details = details, ProjectId = rev.ProjectId == 0 ? null : rev.ProjectId, RevNumber = rev.Number });
}
