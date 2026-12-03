using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace CostCast.Infrastructure.Data;

/// <summary>
/// Used by the EF tools and by the migration tool in the release package (efbundle.exe) instead of starting the
/// whole site, which needs the server settings. The deploy script passes the real connection with --connection;
/// the default below is the local Podman database.
/// </summary>
public sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<CostCastDbContext>
{
    public CostCastDbContext CreateDbContext(string[] args)
    {
        var cs = Environment.GetEnvironmentVariable("ConnectionStrings__CostCast")
                 ?? "Host=localhost;Port=5433;Database=costcast;Username=costcast;Password=costcast_dev";
        return new CostCastDbContext(new DbContextOptionsBuilder<CostCastDbContext>().UseNpgsql(cs).Options);
    }
}
