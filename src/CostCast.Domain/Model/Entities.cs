namespace CostCast.Domain.Model;

/// <summary>A person who can sign in. Identity comes from the institution directory; roles are assigned by an admin.</summary>
public class User
{
    public int Id { get; set; }
    /// <summary>Directory account, e.g. kurum\ekaya. Unique; always stored through <see cref="NormalizeAccount"/>.</summary>
    public required string Account { get; set; }

    public static string NormalizeAccount(string account) => account.Trim().ToLowerInvariant();
    public required string DisplayName { get; set; }
    public string? Email { get; set; }
    public UserRoles Roles { get; set; }
    public bool Active { get; set; } = true;
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? LastSignInAt { get; set; }

    /// <summary>The user's own Azure DevOps personal access token, encrypted (never stored or shown in plain text).</summary>
    public string? AzureToken { get; set; }
    public DateTimeOffset? AzureTokenSetAt { get; set; }
    /// <summary>Expiry date the user entered (Azure DevOps shows it when the token is created); used for reminders.</summary>
    public DateOnly? AzureTokenExpiresOn { get; set; }
    /// <summary>Set when Azure DevOps refused the token (expired or revoked); cleared when a new token is saved.</summary>
    public string? AzureTokenError { get; set; }
}

public class Unit
{
    public int Id { get; set; }
    public required string Name { get; set; }
    public bool Active { get; set; } = true;
}

public class Title
{
    public int Id { get; set; }
    public required string Name { get; set; }
    /// <summary>The five predefined titles cannot be deleted.</summary>
    public bool Predefined { get; set; }
    public int SortOrder { get; set; }
}

/// <summary>Currencies of entered amounts. Everything is entered in USD; only tables saved before the switch are TL.</summary>
public static class Currencies
{
    public const string Usd = "USD";
    public const string Try = "TRY";
}

/// <summary>Unvan maliyetleri tablosu: monthly cost per title, valid from a month on.</summary>
public class TitleCostTable
{
    public int Id { get; set; }
    public DateOnly EffectiveFrom { get; set; }
    /// <summary>USD for every new table. TRY for tables saved before the switch to USD (converted at each Rev's rate).</summary>
    public string Currency { get; set; } = Currencies.Usd;
    public DateTimeOffset SavedAt { get; set; }
    /// <summary>Null for tables loaded at installation.</summary>
    public int? SavedById { get; set; }
    public User? SavedBy { get; set; }
    public List<TitleCostEntry> Entries { get; set; } = [];
}

public class TitleCostEntry
{
    public int Id { get; set; }
    public int TableId { get; set; }
    public int TitleId { get; set; }
    public Title? Title { get; set; }
    public decimal MonthlyCost { get; set; }
}

/// <summary>Defaults new Revs start with (Unvanlar ve Maliyetler › Varsayılan oranlar).</summary>
public class AppSettings
{
    public int Id { get; set; } = 1;
    /// <summary>Salary raise percent per calendar month.</summary>
    public Costing.RaiseSchedule SalaryRaises { get; set; } = Costing.RaiseSchedule.Default;
    public decimal PriceIncreasePercent { get; set; } = 30m;
    public decimal KurumPayiPercent { get; set; } = 7m;
    public decimal TolerancePercent { get; set; } = 15m;
    public decimal UsdRate { get; set; } = 43m;
    public DateOnly UsdRateDate { get; set; }
}

public class Project
{
    public int Id { get; set; }
    public required string Name { get; set; }
    public required string Client { get; set; }
    public DateOnly PlannedStart { get; set; }
    public int DurationMonths { get; set; }
    public ProjectStatus Status { get; set; }
    public string? OutcomeReason { get; set; }
    public string? OutcomeNote { get; set; }
    public DateTimeOffset? ClosedAt { get; set; }
    /// <summary>Linked Azure DevOps project (name), optional; meeting notes are published there.</summary>
    public string? AzureDevOpsProject { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public List<ProjectMember> Members { get; set; } = [];
    public List<ProjectUnit> Units { get; set; } = [];
    public List<Rev> Revs { get; set; } = [];
    public List<Issue> Issues { get; set; } = [];
}

/// <summary>A project manager of a project. At most two per project.</summary>
public class ProjectMember
{
    public int ProjectId { get; set; }
    public int UserId { get; set; }
    public User? User { get; set; }
}

public class ProjectUnit
{
    public int ProjectId { get; set; }
    public int UnitId { get; set; }
    public Unit? Unit { get; set; }
}

/// <summary>One negotiation round: the client's contract, our contract, the cost and the offer letter.</summary>
public class Rev
{
    public int Id { get; set; }
    public int ProjectId { get; set; }
    public Project? Project { get; set; }
    /// <summary>0, 1, 2 … shown as "Rev.3".</summary>
    public int Number { get; set; }
    public RevKind Kind { get; set; }
    public RevStatus Status { get; set; }
    /// <summary>Required for price-only Revs: what the client asked for.</summary>
    public string? Reason { get; set; }
    public DateOnly? ReceivedOn { get; set; }
    public DateOnly? ResponseDue { get; set; }
    public int? CopiedFromRevId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public int CreatedById { get; set; }
    /// <summary>Concurrency token (PostgreSQL xmin): two PMs saving the same Rev at once get a clear conflict instead of overwriting each other.</summary>
    public uint Version { get; set; }
    public DateOnly? SentOn { get; set; }
    public int? SentById { get; set; }
    /// <summary>Decision on new title costs: null = not decided yet (blocks marking as sent).</summary>
    public bool? UsesNewTitleCosts { get; set; }
    /// <summary>The newest title-cost table the decision was made against; a newer table asks for the decision again.</summary>
    public int? TitleCostDecisionTableId { get; set; }
    /// <summary>The table the Rev used before switching to new title costs, so "keep the old costs" can go back to it.</summary>
    public int? TitleCostBaseTableId { get; set; }

    public RevAssumptions Assumptions { get; set; } = new();
    public List<PersonnelLine> PersonnelLines { get; set; } = [];
    public List<OtherCostLine> OtherCostLines { get; set; } = [];
    public List<ContractChange> ContractChanges { get; set; } = [];
    public List<Note> Notes { get; set; } = [];
    public List<Document> Documents { get; set; } = [];
    public List<PaymentPlanItem> PaymentPlan { get; set; } = [];
    public OfferLetterSettings OfferLetter { get; set; } = new();
    /// <summary>Pazarlık: the amount the client asked for (null = no target). Can be set after sending.</summary>
    public decimal? TargetOffer { get; set; }
    public List<Scenario> Scenarios { get; set; } = [];
}

/// <summary>Assumptions stored with each Rev and frozen when it is sent.</summary>
public class RevAssumptions
{
    public DateOnly ProjectStart { get; set; }
    public int DurationMonths { get; set; }
    public DateOnly PriceDate { get; set; }
    /// <summary>Salary raise percent per calendar month.</summary>
    public Costing.RaiseSchedule SalaryRaises { get; set; } = Costing.RaiseSchedule.Default;
    public decimal PriceIncreasePercent { get; set; }
    public decimal KurumPayiPercent { get; set; }
    public decimal TolerancePercent { get; set; }
    public decimal UsdRate { get; set; }
    public DateOnly UsdRateDate { get; set; }
    /// <summary>Latest title-cost table this Rev uses; later tables are ignored until the team decides to update.</summary>
    public int TitleCostTableId { get; set; }
}

public class PersonnelLine
{
    public int Id { get; set; }
    public int RevId { get; set; }
    public int UnitId { get; set; }
    public Unit? Unit { get; set; }
    public int TitleId { get; set; }
    public Title? Title { get; set; }
    public int People { get; set; }
    public int StartMonth { get; set; }
    public int Months { get; set; }
    public decimal WorkRatioPercent { get; set; } = 100m;
    public int SortOrder { get; set; }
    /// <summary>Line in the Rev this one was copied from, to highlight changes.</summary>
    public int? CopiedFromLineId { get; set; }
}

/// <summary>Diğer gider kategorisi (Seyahat, Demirbaş, Donanım …): managed by admins, chosen on each other cost line.</summary>
public class OtherCostCategory
{
    public int Id { get; set; }
    public required string Name { get; set; }
    /// <summary>A passive category is not offered for new lines; lines that use it keep it.</summary>
    public bool Active { get; set; } = true;
    public int SortOrder { get; set; }
}

public class OtherCostLine
{
    public int Id { get; set; }
    public int RevId { get; set; }
    public int CategoryId { get; set; }
    /// <summary>Açıklama: free text next to the category (e.g. "Ankara saha ziyaretleri"); may be empty.</summary>
    public required string Name { get; set; }

    /// <summary>"Seyahat · Ankara saha ziyaretleri", or just the category when there is no description.</summary>
    public string Label(IReadOnlyDictionary<int, string> categories)
    {
        var category = categories.GetValueOrDefault(CategoryId, "Diğer");
        return string.IsNullOrWhiteSpace(Name) ? category : $"{category} · {Name}";
    }
    public string? Hint { get; set; }
    public decimal Price { get; set; }
    public int PurchaseMonth { get; set; }
    public int SortOrder { get; set; }
    public int? CopiedFromLineId { get; set; }
}

public class ContractChange
{
    public int Id { get; set; }
    public int RevId { get; set; }
    public required string ArticleNo { get; set; }
    public string? Title { get; set; }
    public ContractChangeKind Kind { get; set; }
    public string? Before { get; set; }
    public string? After { get; set; }
    public string? ClientComment { get; set; }
    public ChangeImpact Impact { get; set; }
    public string? CostLink { get; set; }
}

public class Note
{
    public int Id { get; set; }
    public int RevId { get; set; }
    public int AuthorId { get; set; }
    public User? Author { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public required string Text { get; set; }
    /// <summary>Last change of the text by its author or a team lead (null: as written).</summary>
    public DateTimeOffset? EditedAt { get; set; }
    public PublishState PublishState { get; set; }
    public int? AzureWorkItemId { get; set; }
    public string? PublishError { get; set; }
}

/// <summary>Açık konu: tracked across Revs of a project.</summary>
public class Issue
{
    public int Id { get; set; }
    public int ProjectId { get; set; }
    public int? RevId { get; set; }
    public string? ArticleNo { get; set; }
    public required string Text { get; set; }
    public bool Done { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

public class Document
{
    public int Id { get; set; }
    public int RevId { get; set; }
    public DocumentKind Kind { get; set; }
    public required string FileName { get; set; }
    public required string ContentType { get; set; }
    public long Size { get; set; }
    public required string Sha256 { get; set; }
    /// <summary>File bytes live in their own table so listing a Rev never loads them.</summary>
    public DocumentContent? Content { get; set; }
    /// <summary>A replaced file is kept with Replaced = true (history).</summary>
    public bool Replaced { get; set; }
    /// <summary>For offer letters: the offer amount the document was generated with (stale when it differs).</summary>
    public decimal? OfferAmount { get; set; }
    /// <summary>For the client's contract: what the automatic article comparison found (or why it could not run).</summary>
    public string? ComparisonNote { get; set; }
    public DateTimeOffset UploadedAt { get; set; }
    public int UploadedById { get; set; }
}

public class DocumentContent
{
    public int DocumentId { get; set; }
    public byte[] Bytes { get; set; } = [];
}

/// <summary>A saved "what if" for a Rev (Pazarlık). It never changes the Rev until it is applied.</summary>
public class Scenario
{
    public int Id { get; set; }
    public int RevId { get; set; }
    public required string Note { get; set; }
    public CostCast.Domain.Costing.ScenarioChanges Changes { get; set; } = CostCast.Domain.Costing.ScenarioChanges.None;
    public DateTimeOffset CreatedAt { get; set; }
    public int CreatedById { get; set; }
    /// <summary>The name when saved ("20 ay · Yazılım 5 → 4 kişi"), so an applied scenario still says what it changed.</summary>
    public string? Name { get; set; }
    /// <summary>When the scenario was applied to its (draft) Rev.</summary>
    public DateTimeOffset? AppliedAt { get; set; }
}

public class PaymentPlanItem
{
    public int Id { get; set; }
    public int RevId { get; set; }
    public required string Condition { get; set; }
    public decimal Percent { get; set; }
    public int SortOrder { get; set; }
}

public class OfferLetterSettings
{
    public string Template { get; set; } = "standard";
    public int ValidityDays { get; set; } = 30;
    public string Signer { get; set; } = "";
    public string Intro { get; set; } = "contract";
    public bool ShowTable { get; set; } = true;
    public bool ShowPersonMonths { get; set; } = true;
    public bool ShowSharesSeparately { get; set; }
    public bool ShowPaymentPlan { get; set; } = true;
    public bool ShowAmountInWords { get; set; } = true;
    public bool ShowUsd { get; set; } = true;
    public bool ShowVatNote { get; set; } = true;

    /// <summary>Copy for a new Rev; the intro paragraph follows the new Rev's kind.</summary>
    public OfferLetterSettings Clone(string intro)
    {
        var copy = (OfferLetterSettings)MemberwiseClone();
        copy.Intro = intro;
        return copy;
    }
}

/// <summary>Who did what and when (marking as sent, unlocking with a reason, closing a project …).</summary>
public class AuditEntry
{
    public long Id { get; set; }
    public DateTimeOffset At { get; set; }
    public int? UserId { get; set; }
    public required string Action { get; set; }
    public string? Entity { get; set; }
    public int? EntityId { get; set; }
    public string? Details { get; set; }
    /// <summary>Project the action belongs to (filled in on save, also for a project created in the same action).</summary>
    public int? ProjectId { get; set; }
    public Project? Project { get; set; }
    public int? RevNumber { get; set; }
}
