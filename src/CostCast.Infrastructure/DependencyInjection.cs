using CostCast.Infrastructure.Data;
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
        services.AddDbContext<CostCastDbContext>(o => o.UseNpgsql(cs));
        return services;
    }
}
