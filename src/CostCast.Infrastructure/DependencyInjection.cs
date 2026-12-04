using CostCast.Infrastructure.Auth;
using CostCast.Infrastructure.AzureDevOps;
using CostCast.Infrastructure.Catalog;
using CostCast.Infrastructure.Projects;
using CostCast.Infrastructure.Revs;
using CostCast.Infrastructure.Data;
using CostCast.Infrastructure.Users;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace CostCast.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddCostCastInfrastructure(this IServiceCollection services, IConfiguration config)
    {
        var cs = config.GetConnectionString("CostCast")
            ?? throw new InvalidOperationException("Connection string 'CostCast' is missing (appsettings or environment variable ConnectionStrings__CostCast).");
        // Split queries: loading a project with its members and Revs (several lists at once) runs one SQL query per
        // list instead of one joined query whose rows multiply as data grows.
        services.AddDbContext<CostCastDbContext>(o => o.UseNpgsql(cs, n => n.UseQuerySplittingBehavior(QuerySplittingBehavior.SplitQuery)));

        // Directory: all settings come from the "Directory" section only.
        services.Configure<DirectoryOptions>(config.GetSection(DirectoryOptions.Section));
        var mode = config.GetSection(DirectoryOptions.Section)["Mode"] ?? "Ldap";
        if (string.Equals(mode, "Development", StringComparison.OrdinalIgnoreCase))
            services.AddSingleton<IDirectoryAuthenticator, DevelopmentDirectoryAuthenticator>();
        else
            services.AddSingleton<IDirectoryAuthenticator, LdapDirectoryAuthenticator>();

        services.AddSingleton(TimeProvider.System);
        services.AddScoped<SignInService>();
        services.AddScoped<UserAdminService>();
        services.AddScoped<CatalogService>();
        services.AddScoped<RevCalculator>();
        services.AddScoped<ProjectService>();
        services.AddScoped<RevService>();
        services.AddScoped<NotePublisher>();
        services.AddScoped<AzureTokenService>();
        services.AddScoped<Audit.AuditService>();
        services.AddScoped<Reports.ReportService>();

        // Azure DevOps Server: the real client when switched on (AzureDevOps:Enabled), sample data only when development
        // asks for it (AzureDevOps:UseSampleData), otherwise off: no projects and nothing published.
        services.Configure<AzureDevOpsOptions>(config.GetSection(AzureDevOpsOptions.Section));
        var azure = config.GetSection(AzureDevOpsOptions.Section);
        if (azure.GetValue<bool>("Enabled"))
            services.AddSingleton<IAzureDevOpsClient, HttpAzureDevOpsClient>();
        else if (azure.GetValue<bool>("UseSampleData"))
            services.AddSingleton<IAzureDevOpsClient, FakeAzureDevOpsClient>();
        else
            services.AddSingleton<IAzureDevOpsClient, DisabledAzureDevOpsClient>();
        return services;
    }
}
