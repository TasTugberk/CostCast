using Microsoft.Extensions.Options;

namespace CostCast.Infrastructure.AzureDevOps;

/// <summary>"AzureDevOps" section of appsettings.json. Placeholder address until the integration is switched on.</summary>
public sealed class AzureDevOpsOptions
{
    public const string Section = "AzureDevOps";
    public bool Enabled { get; set; }
    public string BaseUrl { get; set; } = "https://azuredevops.kurum.local/KurumKoleksiyonu";
    public string ApiVersion { get; set; } = "7.1";
    public string WorkItemType { get; set; } = "Task";
    /// <summary>"Windows": the app pool's Windows account. "Pat": a personal access token of a CostCast service user.</summary>
    public string Auth { get; set; } = "Windows";
    /// <summary>Only for Auth = "Pat". Keep it out of the repo: set it on the server (appsettings.Production.json or AzureDevOps__PersonalAccessToken).</summary>
    public string? PersonalAccessToken { get; set; }
    public int TimeoutSeconds { get; set; } = 20;
}

public sealed record AzureProject(string Name, string? Description, DateTimeOffset? LastUpdated);

/// <summary>Azure DevOps Server (on-premises). Only the parts CostCast needs.</summary>
public interface IAzureDevOpsClient
{
    /// <summary>Projects the signed-in user is a member of.</summary>
    Task<IReadOnlyList<AzureProject>> ListProjectsAsync(CancellationToken ct = default);

    string ProjectUrl(string project);

    /// <summary>Creates a work item (meeting task) and returns its id.</summary>
    Task<int> CreateWorkItemAsync(string project, string title, string description, CancellationToken ct = default);

    string WorkItemUrl(string project, int id);
}

/// <summary>Used until the real server is connected (AzureDevOps:Enabled = false). Returns sample projects.</summary>
public sealed class FakeAzureDevOpsClient(IOptions<AzureDevOpsOptions> options) : IAzureDevOpsClient
{
    private static readonly AzureProject[] Sample =
    [
        new("SAHA-IZLEME", "Saha İzleme Sistemi", new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.FromHours(3))),
        new("TELEMETRI-2", "Telemetri Altyapısı Faz 2", new DateTimeOffset(2026, 11, 27, 9, 0, 0, TimeSpan.FromHours(3))),
        new("SENSOR-PLATFORM", "Akıllı Sensör Platformu", new DateTimeOffset(2026, 12, 2, 9, 0, 0, TimeSpan.FromHours(3)))
    ];

    public Task<IReadOnlyList<AzureProject>> ListProjectsAsync(CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<AzureProject>>(Sample);

    public string ProjectUrl(string project) => options.Value.BaseUrl.TrimEnd('/') + "/" + Uri.EscapeDataString(project);

    private static int _next = 48230;

    public Task<int> CreateWorkItemAsync(string project, string title, string description, CancellationToken ct = default) =>
        Task.FromResult(Interlocked.Increment(ref _next));

    public string WorkItemUrl(string project, int id) => ProjectUrl(project) + "/_workitems/edit/" + id;
}
