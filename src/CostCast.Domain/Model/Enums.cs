namespace CostCast.Domain.Model;

[Flags]
public enum UserRoles
{
    None = 0,
    ProjectManager = 1,
    TeamLead = 2,
    Admin = 4
}

/// <summary>Project outcome. Open projects show "Sıra bizde" or "Müşteride" depending on their latest Rev.</summary>
public enum ProjectStatus { Open, Won, Lost, Cancelled }

/// <summary>Why a Rev was opened.</summary>
public enum RevKind
{
    /// <summary>The client sent a contract (.docx).</summary>
    Contract,
    /// <summary>Contract unchanged; only price, duration or scope changes (reason is required).</summary>
    PriceOnly,
    /// <summary>First offer from a specification, before any contract exists.</summary>
    Specification
}

/// <summary>Taslak / Gönderildi. A sent Rev is frozen.</summary>
public enum RevStatus { Draft, Sent }

/// <summary>
/// Does a changed contract article affect the cost, the schedule (süre) or both? One answer per article.
/// Unknown is temporary and blocks marking the Rev as sent. Stored as text; "Yes" of older versions became Cost.
/// </summary>
public enum ChangeImpact { NotEvaluated, Cost, Time, CostAndTime, No, Unknown }

public static class ChangeImpactExtensions
{
    /// <summary>Answered for good: an effect was chosen or "Etkilemiyor".</summary>
    public static bool IsDecided(this ChangeImpact i) => i is ChangeImpact.Cost or ChangeImpact.Time or ChangeImpact.CostAndTime or ChangeImpact.No;
}

public enum ContractChangeKind { Changed, Added, Removed, AddedManually }

public enum DocumentKind { ClientContract, OurContract, OfferLetter, BackingFile }

/// <summary>Publishing a meeting note to Azure DevOps as a work item.</summary>
public enum PublishState { NotRequested, Pending, Published, Failed }
