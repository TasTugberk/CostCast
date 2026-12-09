using System.Text;
using System.Text.RegularExpressions;
using CostCast.Domain.Model;
using CostCast.Infrastructure.Data;
using CostCast.Infrastructure.Projects;
using Microsoft.EntityFrameworkCore;

namespace CostCast.Infrastructure.Audit;

/// <param name="Category">project, rev, files, negotiation, users, catalog, categories (null = all).</param>
public sealed record AuditQuery(DateOnly? From, DateOnly? To, int? UserId, int? ProjectId, string? Category, string? Text, int Page = 1);

public sealed record AuditItem(long Id, DateTimeOffset At, string User, string Action, string ActionLabel, string Category,
    int? ProjectId, string? ProjectName, int? RevNumber, string Details);

public sealed record AuditFilterOption(int Id, string Name);

public sealed record AuditPage(List<AuditItem> Items, int Total, int Page, int PageSize,
    List<AuditFilterOption> Users, List<AuditFilterOption> Projects, bool SeesAll);

/// <summary>
/// Değişiklik kaydı: who did what and when. Team leaders and admins see everything; a PM sees the entries of the
/// projects they manage. Entries are never changed or deleted.
/// </summary>
public sealed partial class AuditService(CostCastDbContext db, TimeProvider clock)
{
    public const int PageSize = 50;

    private static readonly Dictionary<string, (string Label, string Category)> Actions = new()
    {
        ["project.create"] = ("Proje oluşturuldu", "project"),
        ["project.pms"] = ("Proje yöneticileri değişti", "project"),
        ["project.azure"] = ("Azure DevOps bağlantısı", "project"),
        ["project.close"] = ("Proje sonuçlandırıldı", "project"),
        ["project.reopen"] = ("Sonuç geri alındı", "project"),
        ["project.update"] = ("Proje bilgileri değişti", "project"),
        ["project.delete"] = ("Proje silindi", "project"),
        ["rev.open"] = ("Rev açıldı", "rev"),
        ["rev.send"] = ("Rev gönderildi", "rev"),
        ["rev.unlock"] = ("Rev kilidi açıldı", "rev"),
        ["rev.title-costs"] = ("Unvan maliyetleri kararı", "rev"),
        ["rev.info"] = ("Rev bilgileri değişti", "rev"),
        ["rev.delete"] = ("Rev silindi", "rev"),
        ["rev.note-edit"] = ("Not düzeltildi", "rev"),
        ["rev.note-delete"] = ("Not silindi", "rev"),
        ["rev.scenario"] = ("Pazarlık senaryosu uygulandı", "negotiation"),
        ["rev.upload"] = ("Dosya yüklendi", "files"),
        ["rev.remove-file"] = ("Dosya kaldırıldı", "files"),
        ["rev.offer-letter"] = ("Teklif belgesi oluşturuldu", "files"),
        ["user.add"] = ("Kullanıcı eklendi", "users"),
        ["user.update"] = ("Kullanıcı değişti", "users"),
        ["user.bootstrap-admin"] = ("İlk yönetici girişi", "users"),
        ["title-costs.add"] = ("Unvan maliyetleri kaydedildi", "catalog"),
        ["title.add"] = ("Unvan eklendi", "catalog"),
        ["unit.add"] = ("Birim eklendi", "catalog"),
        ["title.rename"] = ("Unvan adı değişti", "catalog"),
        ["title.delete"] = ("Unvan silindi", "catalog"),
        ["unit.rename"] = ("Birim adı değişti", "catalog"),
        ["unit.delete"] = ("Birim silindi", "catalog"),
        ["title-costs.delete"] = ("Unvan maliyetleri tablosu silindi", "catalog"),
        ["settings.rates"] = ("Varsayılan oranlar değişti", "catalog"),
        ["category.add"] = ("Gider kategorisi eklendi", "categories"),
        ["category.update"] = ("Gider kategorisi değişti", "categories"),
        ["category.move"] = ("Gider kategorisi sırası değişti", "categories"),
        ["category.delete"] = ("Gider kategorisi silindi", "categories")
    };

    // Codes stored in details, shown in Turkish.
    private static readonly (string Code, string Text)[] Words =
    [
        ("ClientContract", "Müşterinin sözleşmesi"), ("OurContract", "Bizim sözleşmemiz"), ("OfferLetter", "Teklif belgesi"), ("BackingFile", "Dayanak dosyası"),
        ("PriceOnly", "Sözleşme değişmedi"), ("Specification", "Şartname"), ("Contract", "Sözleşme"),
        ("Won", "Kabul edildi"), ("Lost", "Kaybedildi"), ("Cancelled", "İptal edildi"), ("Open", "Açık"),
        ("ProjectManager", "PM"), ("TeamLead", "Takım lideri"), ("Admin", "Yönetici"), ("None", "rol yok")
    ];

    [GeneratedRegex(@"\b[A-Z][A-Za-z]+\b")]
    private static partial Regex Code();

    public static string CategoryOf(string action) => Actions.TryGetValue(action, out var a) ? a.Category : "other";

    public async Task<AuditPage> ListAsync(Actor actor, AuditQuery q, CancellationToken ct = default)
    {
        var scoped = Scoped(actor);
        var total = await Filter(scoped, q).CountAsync(ct);
        var page = Math.Max(1, q.Page);
        var rows = await Filter(scoped, q).OrderByDescending(a => a.At).ThenByDescending(a => a.Id)
            .Skip((page - 1) * PageSize).Take(PageSize).ToListAsync(ct);
        var names = await Names(ct);

        var userOptions = await scoped.Where(a => a.UserId != null).Select(a => a.UserId!.Value).Distinct().ToListAsync(ct);
        var projectOptions = await scoped.Where(a => a.ProjectId != null).Select(a => a.ProjectId!.Value).Distinct().ToListAsync(ct);
        return new AuditPage(rows.Select(r => ToItem(r, names)).ToList(), total, page, PageSize,
            userOptions.Select(id => new AuditFilterOption(id, names.Users.GetValueOrDefault(id, "?"))).OrderBy(o => o.Name, StringComparer.Create(Domain.Formatting.Tr.Culture, true)).ToList(),
            projectOptions.Select(id => new AuditFilterOption(id, names.Projects.GetValueOrDefault(id, "?"))).OrderBy(o => o.Name, StringComparer.Create(Domain.Formatting.Tr.Culture, true)).ToList(),
            actor.SeesAll);
    }

    /// <summary>The filtered entries as CSV for Excel (UTF-8 with BOM, ";" separated as Turkish Excel expects). At most 10.000 rows.</summary>
    public async Task<byte[]> CsvAsync(Actor actor, AuditQuery q, CancellationToken ct = default)
    {
        var rows = await Filter(Scoped(actor), q).OrderByDescending(a => a.At).ThenByDescending(a => a.Id).Take(10_000).ToListAsync(ct);
        var names = await Names(ct);
        var sb = new StringBuilder();
        sb.AppendLine(Csv.Row("Zaman", "Kişi", "İşlem", "Proje", "Rev", "Ayrıntı"));
        foreach (var i in rows.Select(r => ToItem(r, names)))
            sb.AppendLine(Csv.Row(i.At.ToOffset(clock.GetLocalNow().Offset).ToString("yyyy-MM-dd HH:mm"), i.User, i.ActionLabel, i.ProjectName ?? "", i.RevNumber is { } n ? "Rev." + n : "", i.Details));
        return Csv.Bytes(sb);
    }

    private IQueryable<AuditEntry> Scoped(Actor actor)
    {
        var q = db.AuditEntries.AsNoTracking();
        if (actor.SeesAll) return q;
        var mine = db.Set<ProjectMember>().Where(m => m.UserId == actor.Id).Select(m => m.ProjectId);
        return q.Where(a => a.ProjectId != null && mine.Contains(a.ProjectId.Value));
    }

    private IQueryable<AuditEntry> Filter(IQueryable<AuditEntry> q, AuditQuery f)
    {
        var offset = clock.GetLocalNow().Offset;
        if (f.From is { } from) { var t = new DateTimeOffset(from.ToDateTime(TimeOnly.MinValue), offset); q = q.Where(a => a.At >= t); }
        if (f.To is { } to) { var t = new DateTimeOffset(to.AddDays(1).ToDateTime(TimeOnly.MinValue), offset); q = q.Where(a => a.At < t); }
        if (f.UserId is { } u) q = q.Where(a => a.UserId == u);
        if (f.ProjectId is { } p) q = q.Where(a => a.ProjectId == p);
        if (!string.IsNullOrWhiteSpace(f.Category))
        {
            var codes = Actions.Where(a => a.Value.Category == f.Category).Select(a => a.Key).ToList();
            q = q.Where(a => codes.Contains(a.Action));
        }
        if (!string.IsNullOrWhiteSpace(f.Text))
        {
            var text = f.Text.Trim().ToLower();
            q = q.Where(a => a.Details != null && a.Details.ToLower().Contains(text));
        }
        return q;
    }

    private sealed record NameMaps(Dictionary<int, string> Users, Dictionary<int, string> Projects);

    private async Task<NameMaps> Names(CancellationToken ct) => new(
        await db.Users.AsNoTracking().ToDictionaryAsync(u => u.Id, u => u.DisplayName, ct),
        await db.Projects.AsNoTracking().ToDictionaryAsync(p => p.Id, p => p.Name, ct));

    private static AuditItem ToItem(AuditEntry a, NameMaps n)
    {
        var (label, category) = Actions.TryGetValue(a.Action, out var x) ? x : (a.Action, "other");
        var details = a.Details ?? "";
        // PM ids → names; codes → Turkish words.
        if (a.Action == "project.pms")
            details = string.Join(", ", details.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(s => int.TryParse(s, out var id) ? n.Users.GetValueOrDefault(id, "?") : s));
        else
            details = Code().Replace(details, m => Words.FirstOrDefault(w => w.Code == m.Value).Text ?? m.Value);
        // Dates stored as 2026-12-22 read as "22 Ara 2026", like everywhere else on screen.
        details = System.Text.RegularExpressions.Regex.Replace(details, @"\b\d{4}-\d{2}-\d{2}\b",
            m => DateOnly.TryParseExact(m.Value, "yyyy-MM-dd", out var d) ? d.ToString("d MMM yyyy", Domain.Formatting.Tr.Culture) : m.Value);
        return new AuditItem(a.Id, a.At, a.UserId is { } uid ? n.Users.GetValueOrDefault(uid, "?") : "Sistem", a.Action, label, category,
            a.ProjectId, a.ProjectId is { } pid ? n.Projects.GetValueOrDefault(pid) : null, a.RevNumber, details);
    }
}

/// <summary>CSV for Turkish Excel: ";" separated, quoted when needed, UTF-8 with BOM so "ş, ğ, ı" open correctly.</summary>
public static class Csv
{
    public static string Row(params string[] cells) => string.Join(";", cells.Select(Cell));

    private static string Cell(string s)
    {
        // Formula injection guard (OWASP): a cell starting with = + - @ tab or CR is shown as text in Excel.
        if (s.Length > 0 && "=+-@\t\r".Contains(s[0]) && !decimal.TryParse(s, System.Globalization.NumberStyles.Number, Domain.Formatting.Tr.Culture, out _)) s = "'" + s;
        return s.IndexOfAny([';', '"', '\n', '\r']) >= 0 ? "\"" + s.Replace("\"", "\"\"") + "\"" : s;
    }

    public static byte[] Bytes(StringBuilder sb) => [.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes(sb.ToString())];
}
