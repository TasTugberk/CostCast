using CostCast.Domain.Model;
using Microsoft.EntityFrameworkCore;

namespace CostCast.Infrastructure.Data;

public class CostCastDbContext(DbContextOptions<CostCastDbContext> options) : DbContext(options)
{
    public DbSet<User> Users => Set<User>();
    public DbSet<Unit> Units => Set<Unit>();
    public DbSet<Title> Titles => Set<Title>();
    public DbSet<OtherCostCategory> OtherCostCategories => Set<OtherCostCategory>();
    public DbSet<TitleCostTable> TitleCostTables => Set<TitleCostTable>();
    public DbSet<AppSettings> Settings => Set<AppSettings>();
    public DbSet<Project> Projects => Set<Project>();
    public DbSet<Rev> Revs => Set<Rev>();
    public DbSet<Note> Notes => Set<Note>();
    public DbSet<Issue> Issues => Set<Issue>();
    public DbSet<Document> Documents => Set<Document>();
    public DbSet<AuditEntry> AuditEntries => Set<AuditEntry>();

    /// <summary>PostgreSQL "timestamp with time zone" only accepts UTC; convert every DateTimeOffset on save.</summary>
    protected override void ConfigureConventions(ModelConfigurationBuilder c)
    {
        c.Properties<DateTimeOffset>().HaveConversion<UtcDateTimeOffsetConverter>();
        c.Properties<DateTimeOffset?>().HaveConversion<UtcDateTimeOffsetConverter>();
        // Salary raises by month: twelve numbers in one column, e.g. "10;0;0;0;0;0;8;0;0;0;0;0".
        c.Properties<Domain.Costing.RaiseSchedule>().HaveConversion<RaiseScheduleConverter>().HaveMaxLength(200);
    }

    private sealed class UtcDateTimeOffsetConverter() : Microsoft.EntityFrameworkCore.Storage.ValueConversion.ValueConverter<DateTimeOffset, DateTimeOffset>(
        v => v.ToUniversalTime(), v => v);

    private sealed class RaiseScheduleConverter() : Microsoft.EntityFrameworkCore.Storage.ValueConversion.ValueConverter<Domain.Costing.RaiseSchedule, string>(
        v => v.Serialize(), v => Domain.Costing.RaiseSchedule.Parse(v));

    protected override void OnModelCreating(ModelBuilder b)
    {
        // Decimals without an explicit precision map to PostgreSQL "numeric" (exact, unconstrained).

        b.Entity<User>(e =>
        {
            e.Property(x => x.Account).HasMaxLength(200); // stored lower-case, see User.NormalizeAccount
            e.HasIndex(x => x.Account).IsUnique();
            e.Property(x => x.DisplayName).HasMaxLength(200);
            e.Property(x => x.Email).HasMaxLength(320);
            e.Property(x => x.AzureToken).HasMaxLength(2000);
            e.Property(x => x.AzureTokenError).HasMaxLength(300);
        });

        b.Entity<Unit>(e => { e.Property(x => x.Name).HasMaxLength(120); e.HasIndex(x => x.Name).IsUnique(); });
        b.Entity<Title>(e => { e.Property(x => x.Name).HasMaxLength(120); e.HasIndex(x => x.Name).IsUnique(); });
        b.Entity<OtherCostCategory>(e => { e.ToTable("OtherCostCategories"); e.Property(x => x.Name).HasMaxLength(120); e.HasIndex(x => x.Name).IsUnique(); });

        b.Entity<TitleCostTable>(e =>
        {
            e.HasIndex(x => x.EffectiveFrom).IsUnique();
            e.Property(x => x.Currency).HasMaxLength(3);
            e.HasMany(x => x.Entries).WithOne().HasForeignKey(x => x.TableId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.SavedBy).WithMany().HasForeignKey(x => x.SavedById).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<TitleCostEntry>(e =>
        {
            e.ToTable("TitleCostEntries");
            e.HasIndex(x => new { x.TableId, x.TitleId }).IsUnique();
            e.Property(x => x.MonthlyCost).HasPrecision(18, 2);
        });

        b.Entity<AppSettings>(e =>
        {
            e.ToTable("AppSettings", t => t.HasCheckConstraint("CK_AppSettings_Single", "\"Id\" = 1"));
            e.Property(x => x.UsdRate).HasPrecision(18, 4);
        });

        b.Entity<Project>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(200);
            e.Property(x => x.Client).HasMaxLength(200);
            e.Property(x => x.AzureDevOpsProject).HasMaxLength(200);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            e.HasMany(x => x.Members).WithOne().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Cascade);
            e.HasMany(x => x.Units).WithOne().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Cascade);
            e.HasMany(x => x.Revs).WithOne(x => x.Project).HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Cascade);
            e.HasMany(x => x.Issues).WithOne().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<ProjectMember>(e =>
        {
            e.ToTable("ProjectMembers");
            e.HasKey(x => new { x.ProjectId, x.UserId });
            e.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<ProjectUnit>(e =>
        {
            e.ToTable("ProjectUnits");
            e.HasKey(x => new { x.ProjectId, x.UnitId });
            e.HasOne(x => x.Unit).WithMany().HasForeignKey(x => x.UnitId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<Rev>(e =>
        {
            e.HasIndex(x => new { x.ProjectId, x.Number }).IsUnique();
            e.Property(x => x.Version).IsRowVersion();
            e.Property(x => x.Kind).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Reason).HasMaxLength(2000);
            e.Property(x => x.TargetOffer).HasPrecision(18, 4);
            e.OwnsOne(x => x.Assumptions, a =>
            {
                a.Property(p => p.UsdRate).HasPrecision(18, 4);
                a.Property(p => p.TitleCostTableId);
            });
            e.OwnsOne(x => x.OfferLetter, o =>
            {
                o.Property(p => p.Template).HasMaxLength(60);
                o.Property(p => p.Signer).HasMaxLength(200);
                o.Property(p => p.Intro).HasMaxLength(20);
            });
            e.HasMany(x => x.PersonnelLines).WithOne().HasForeignKey(x => x.RevId).OnDelete(DeleteBehavior.Cascade);
            e.HasMany(x => x.OtherCostLines).WithOne().HasForeignKey(x => x.RevId).OnDelete(DeleteBehavior.Cascade);
            e.HasMany(x => x.ContractChanges).WithOne().HasForeignKey(x => x.RevId).OnDelete(DeleteBehavior.Cascade);
            e.HasMany(x => x.Notes).WithOne().HasForeignKey(x => x.RevId).OnDelete(DeleteBehavior.Cascade);
            e.HasMany(x => x.Documents).WithOne().HasForeignKey(x => x.RevId).OnDelete(DeleteBehavior.Cascade);
            e.HasMany(x => x.PaymentPlan).WithOne().HasForeignKey(x => x.RevId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<PersonnelLine>(e =>
        {
            e.ToTable("PersonnelLines");
            e.HasOne(x => x.Unit).WithMany().HasForeignKey(x => x.UnitId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Title).WithMany().HasForeignKey(x => x.TitleId).OnDelete(DeleteBehavior.Restrict);
            e.Property(x => x.WorkRatioPercent).HasPrecision(5, 2);
        });
        b.Entity<OtherCostLine>(e =>
        {
            e.ToTable("OtherCostLines");
            e.HasOne<OtherCostCategory>().WithMany().HasForeignKey(x => x.CategoryId).OnDelete(DeleteBehavior.Restrict);
            e.Property(x => x.Name).HasMaxLength(200);
            e.Property(x => x.Hint).HasMaxLength(400);
            // USD; 6 decimals so TL prices converted at a Rev's rate keep their exact TL value.
            e.Property(x => x.Price).HasPrecision(18, 6);
        });
        b.Entity<ContractChange>(e =>
        {
            e.ToTable("ContractChanges");
            e.Property(x => x.ArticleNo).HasMaxLength(20);
            e.Property(x => x.Title).HasMaxLength(200);
            e.Property(x => x.Kind).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Impact).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.CostLink).HasMaxLength(400);
        });
        b.Entity<Note>(e =>
        {
            e.HasOne(x => x.Author).WithMany().HasForeignKey(x => x.AuthorId).OnDelete(DeleteBehavior.Restrict);
            e.Property(x => x.PublishState).HasConversion<string>().HasMaxLength(20);
            e.HasIndex(x => x.PublishState);
        });
        b.Entity<Issue>(e => e.Property(x => x.ArticleNo).HasMaxLength(20));
        b.Entity<Document>(e =>
        {
            e.Property(x => x.Kind).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.FileName).HasMaxLength(260);
            e.Property(x => x.ContentType).HasMaxLength(120);
            e.Property(x => x.Sha256).HasMaxLength(64);
            e.Property(x => x.ComparisonNote).HasMaxLength(400);
            e.Property(x => x.OfferAmount).HasPrecision(18, 4);
            e.HasOne(x => x.Content).WithOne().HasForeignKey<DocumentContent>(c => c.DocumentId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<DocumentContent>(e => { e.ToTable("DocumentContents"); e.HasKey(x => x.DocumentId); });
        b.Entity<Scenario>(e =>
        {
            e.ToTable("Scenarios");
            e.Property(x => x.Note).HasMaxLength(500);
            e.Property(x => x.Name).HasMaxLength(500);
            // The changes are one small JSON document: duration, head counts and prices keyed by line id.
            var json = new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web);
            e.Property(x => x.Changes).HasColumnType("jsonb").HasConversion(
                v => System.Text.Json.JsonSerializer.Serialize(v, json),
                v => System.Text.Json.JsonSerializer.Deserialize<CostCast.Domain.Costing.ScenarioChanges>(v, json) ?? CostCast.Domain.Costing.ScenarioChanges.None,
                new Microsoft.EntityFrameworkCore.ChangeTracking.ValueComparer<CostCast.Domain.Costing.ScenarioChanges>(
                    (a, b) => System.Text.Json.JsonSerializer.Serialize(a, json) == System.Text.Json.JsonSerializer.Serialize(b, json),
                    v => System.Text.Json.JsonSerializer.Serialize(v, json).GetHashCode(),
                    v => System.Text.Json.JsonSerializer.Deserialize<CostCast.Domain.Costing.ScenarioChanges>(System.Text.Json.JsonSerializer.Serialize(v, json), json)!));
        });
        b.Entity<PaymentPlanItem>(e =>
        {
            e.ToTable("PaymentPlanItems");
            e.Property(x => x.Condition).HasMaxLength(300);
            e.Property(x => x.Percent).HasPrecision(5, 2);
        });
        b.Entity<AuditEntry>(e =>
        {
            e.ToTable("AuditEntries");
            e.Property(x => x.Action).HasMaxLength(80);
            e.Property(x => x.Entity).HasMaxLength(80);
            e.HasIndex(x => x.At);
            e.HasOne(x => x.Project).WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.SetNull);
            e.HasIndex(x => new { x.ProjectId, x.At });
        });

        Seed.Apply(b);
    }
}
