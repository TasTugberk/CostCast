using CostCast.Domain.Model;

namespace CostCast.Infrastructure.Revs;

/// <summary>A rule was broken; the message is shown to the user as is (Turkish). Status is the HTTP status to answer with.</summary>
public sealed class RevException(string message, int status = 400) : Exception(message)
{
    public int Status { get; } = status;
}

public sealed record AssumptionsDto(
    DateOnly ProjectStart, int DurationMonths, DateOnly PriceDate,
    List<decimal> SalaryRaises, decimal PriceIncreasePercent, decimal KurumPayiPercent, decimal TolerancePercent,
    decimal UsdRate, DateOnly UsdRateDate, int TitleCostTableId, DateOnly TitleCostTableDate, string TitleCostTableCurrency);

public sealed record PersonnelLineDto(int? Id, int UnitId, int TitleId, int People, int StartMonth, int Months, decimal WorkRatioPercent, int? CopiedFromLineId);
/// <param name="Name">Açıklama next to the category; may be empty.</param>
public sealed record OtherCostLineDto(int? Id, string Name, string? Hint, decimal Price, int PurchaseMonth, int? CopiedFromLineId, int CategoryId);

public sealed record RowCostDto(int LineId, decimal Cost, decimal PersonMonths, string? FirstMonth, string? LastMonth, bool RunsPastProjectEnd);
public sealed record OtherCostResultDto(int LineId, decimal Cost, string PurchaseMonth);
public sealed record UnitCostDto(string Unit, decimal Cost, decimal PersonMonths, int People);
public sealed record MonthDto(string Month, decimal Personnel, decimal Other);
public sealed record CategoryCostDto(int CategoryId, decimal Cost);
public sealed record CostDto(decimal Personnel, decimal Other, decimal Cost, decimal KurumPayi, decimal Tolerance, decimal Offer, int People, decimal PersonMonths,
    List<UnitCostDto> Units, List<RowCostDto> Rows, List<OtherCostResultDto> Others, List<MonthDto> Months, List<CategoryCostDto> Categories);

/// <summary>A newer title-cost table exists than the one this Rev uses.</summary>
public sealed record TitleCostUpdateDto(int NewTableId, DateOnly NewTableDate, bool? Decided, decimal OfferWithCurrent, decimal OfferWithNew);

public sealed record ContractChangeDto(int Id, string ArticleNo, string? Title, ContractChangeKind Kind, string? Before, string? After, string? ClientComment, ChangeImpact Impact, string? CostLink);
/// <param name="CanEdit">The viewer wrote it, or is a team lead or admin: may fix or delete it.</param>
public sealed record NoteDto(int Id, string Author, DateTimeOffset CreatedAt, string Text, PublishState PublishState, int? AzureWorkItemId, string? AzureUrl, string? PublishError,
    DateTimeOffset? EditedAt = null, bool CanEdit = false);
public sealed record IssueDto(int Id, string Text, string? ArticleNo, int? RevNumber, bool Done);
public sealed record DocumentDto(int Id, DocumentKind Kind, string FileName, long Size, DateTimeOffset UploadedAt, string UploadedBy, bool Replaced, decimal? OfferAmount, string? ComparisonNote);
public sealed record PaymentItemDto(string Condition, decimal Percent);
public sealed record ChecklistStep(string Key, string Label, bool Done, string Detail);
public sealed record PreviousRevDto(int Number, decimal Offer, List<PersonnelLineDto> Personnel, List<OtherCostLineDto> Others);

public sealed record RevDetail(
    int Id, int ProjectId, string ProjectName, string Client, bool ProjectOpen, string? AzureDevOpsProject,
    int Number, RevKind Kind, RevStatus Status, string? Reason, DateOnly? ReceivedOn, DateOnly? ResponseDue,
    DateOnly? SentOn, string? SentBy, int? CopiedFromNumber, bool IsLatest, bool Editable, uint Version,
    AssumptionsDto Assumptions, TitleCostUpdateDto? TitleCostUpdate, CostDto Cost,
    List<PersonnelLineDto> Personnel, List<OtherCostLineDto> Others, PreviousRevDto? Previous,
    List<ContractChangeDto> ContractChanges, List<NoteDto> Notes, List<IssueDto> Issues, List<DocumentDto> Documents,
    List<PaymentItemDto> PaymentPlan, OfferLetterSettings OfferLetter, List<ChecklistStep> Checklist, List<int> RevNumbers,
    // Units chosen for the project: the Maliyet hesabı page shows a section for each, even before it has staff.
    List<int> ProjectUnitIds);

public sealed record SaveCostRequest(uint Version, List<PersonnelLineDto> Personnel, List<OtherCostLineDto> Others);
public sealed record SaveAssumptionsRequest(uint Version, DateOnly? ProjectStart, int? DurationMonths, DateOnly? PriceDate,
    List<decimal> SalaryRaises, decimal PriceIncreasePercent, decimal KurumPayiPercent, decimal TolerancePercent, decimal UsdRate, DateOnly UsdRateDate);
/// <param name="ScenarioId">Optional Pazarlık scenario of the base Rev to start the new Rev from.</param>
public sealed record NewRevRequest(RevKind Kind, string? Reason, int BaseNumber, bool UseCurrentTitleCosts, DateOnly? ResponseDue, int? ScenarioId = null);
public sealed record NewContractChange(string ArticleNo, string? Title, string? After, string? Before, string? ClientComment);

/// <summary>A title-cost table in memory: id, valid-from date and monthly cost per title id.</summary>
public sealed record TitleCostTableRef(int Id, DateOnly EffectiveFrom, Dictionary<int, decimal> Costs, string Currency = Domain.Model.Currencies.Usd)
{
    /// <summary>The table as the engine uses it for a Rev: in USD, a TL table converted at the Rev's rate.</summary>
    public Domain.Costing.TitleCostTable ForRev(decimal usdRate) => new(Projects.RevCalculator.ToMonth(EffectiveFrom), Projects.RevCalculator.InUsd(Costs, Currency, usdRate));
}
