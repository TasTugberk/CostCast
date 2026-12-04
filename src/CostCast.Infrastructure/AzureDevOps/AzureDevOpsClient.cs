using Microsoft.Extensions.Options;

namespace CostCast.Infrastructure.AzureDevOps;

/// <summary>"AzureDevOps" section of appsettings.json. Placeholder address until the integration is switched on.</summary>
public sealed class AzureDevOpsOptions
{
    public const string Section = "AzureDevOps";
    /// <summary>The real Azure DevOps Server is connected.</summary>
    public bool Enabled { get; set; }
    /// <summary>
    /// Development only (appsettings.Development.json): sample projects and pretend work items while
    /// <see cref="Enabled"/> is false. Never set on a server: there, Azure DevOps is simply off until enabled.
    /// </summary>
    public bool UseSampleData { get; set; }
    public string BaseUrl { get; set; } = "https://azuredevops.kurum.local/KurumKoleksiyonu";
    public string ApiVersion { get; set; } = "7.1";
    public string WorkItemType { get; set; } = "Task";
    /// <summary>
    /// "UserPat" (default): each user's own personal access token, entered on the Hesabım page; projects and work items
    /// are the user's own. "Windows": the app pool's Windows account. "Pat": the token of one CostCast service user.
    /// </summary>
    public string Auth { get; set; } = "UserPat";

    public bool PerUser => string.Equals(Auth, "UserPat", StringComparison.OrdinalIgnoreCase);

    /// <summary>Where users create their personal access tokens on the server.</summary>
    public string TokensPageUrl => BaseUrl.TrimEnd('/') + "/_usersSettings/tokens";
    /// <summary>Only for Auth = "Pat". Keep it out of the repo: set it on the server (appsettings.Production.json or AzureDevOps__PersonalAccessToken).</summary>
    public string? PersonalAccessToken { get; set; }
    public int TimeoutSeconds { get; set; } = 20;
}

public sealed record AzureProject(string Name, string? Description, DateTimeOffset? LastUpdated);

/// <summary>Azure DevOps Server (on-premises). Only the parts CostCast needs.</summary>
public interface IAzureDevOpsClient
{
    /// <summary>
    /// false when Azure DevOps is off (AzureDevOps:Enabled false): no projects, nothing is published, and the
    /// screens hide the Azure DevOps parts.
    /// </summary>
    bool Available => true;

    /// <param name="userToken">The user's own token ("UserPat" mode): the result is the projects that user can see.</param>
    Task<IReadOnlyList<AzureProject>> ListProjectsAsync(string? userToken = null, CancellationToken ct = default);

    string ProjectUrl(string project);

    /// <summary>Creates a work item (meeting task) and returns its id. With a user token, Azure shows that user as its creator.</summary>
    Task<int> CreateWorkItemAsync(string project, string title, string description, string? userToken = null, CancellationToken ct = default);

    string WorkItemUrl(string project, int id);
}

/// <summary>Azure DevOps is off (AzureDevOps:Enabled false on a server): no projects, nothing can be published.</summary>
public sealed class DisabledAzureDevOpsClient(IOptions<AzureDevOpsOptions> options) : IAzureDevOpsClient
{
    public bool Available => false;

    public Task<IReadOnlyList<AzureProject>> ListProjectsAsync(string? userToken = null, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<AzureProject>>([]);

    public string ProjectUrl(string project) => options.Value.BaseUrl.TrimEnd('/') + "/" + Uri.EscapeDataString(project);

    public Task<int> CreateWorkItemAsync(string project, string title, string description, string? userToken = null, CancellationToken ct = default) =>
        throw new InvalidOperationException("Azure DevOps is off (AzureDevOps:Enabled is false).");

    public string WorkItemUrl(string project, int id) => ProjectUrl(project) + "/_workitems/edit/" + id;
}

/// <summary>Development only (AzureDevOps:UseSampleData): sample projects and pretend work item numbers.</summary>
public sealed class FakeAzureDevOpsClient(IOptions<AzureDevOpsOptions> options) : IAzureDevOpsClient
{
    private static readonly AzureProject[] Sample =
    [
        new("SAHA-IZLEME", "Saha İzleme Sistemi", new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.FromHours(3))),
        new("TELEMETRI-2", "Telemetri Altyapısı Faz 2", new DateTimeOffset(2026, 11, 27, 9, 0, 0, TimeSpan.FromHours(3))),
        new("SENSOR-PLATFORM", "Akıllı Sensör Platformu", new DateTimeOffset(2026, 12, 2, 9, 0, 0, TimeSpan.FromHours(3)))
    ];

    public Task<IReadOnlyList<AzureProject>> ListProjectsAsync(string? userToken = null, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<AzureProject>>(Sample);

    public string ProjectUrl(string project) => options.Value.BaseUrl.TrimEnd('/') + "/" + Uri.EscapeDataString(project);

    private static int _next = 48230;

    public Task<int> CreateWorkItemAsync(string project, string title, string description, string? userToken = null, CancellationToken ct = default) =>
        Task.FromResult(Interlocked.Increment(ref _next));

    public string WorkItemUrl(string project, int id) => ProjectUrl(project) + "/_workitems/edit/" + id;
}
