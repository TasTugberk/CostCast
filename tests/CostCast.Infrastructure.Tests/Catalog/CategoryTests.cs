using CostCast.Domain.Model;
using CostCast.Infrastructure.Catalog;
using CostCast.Infrastructure.Data;
using CostCast.Infrastructure.Projects;
using CostCast.Infrastructure.Revs;
using CostCast.Infrastructure.AzureDevOps;
using CostCast.Infrastructure.Tests.Revs;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace CostCast.Infrastructure.Tests.Catalog;

/// <summary>Diğer gider kategorileri: managed by admins, chosen on each other cost line, added up per category.</summary>
public class CategoryTests
{
    private readonly CostCastDbContext _db;
    private readonly CatalogService _catalog;
    private readonly RevService _revs;
    private readonly Actor _kaya;
    private readonly int _pid;
    private const int Admin = 1;

    public CategoryTests()
    {
        _db = new(new DbContextOptionsBuilder<CostCastDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        _db.Database.EnsureCreated();
        var clock = new FixedClock(new DateTimeOffset(2026, 12, 7, 9, 0, 0, TimeSpan.Zero));
        _catalog = new CatalogService(_db, clock);
        _revs = new RevService(_db, new FakeAzureDevOpsClient(Options.Create(new AzureDevOpsOptions())), clock);
        var u = new User { Account = "kurum\\ekaya", DisplayName = "E. Kaya", Roles = UserRoles.ProjectManager };
        _db.Users.Add(u);
        _db.SaveChanges();
        _kaya = new Actor(u.Id, UserRoles.ProjectManager);
        _pid = new ProjectService(_db, new RevCalculator(_db), clock)
            .CreateAsync(_kaya, new NewProject("P", "M", new DateOnly(2027, 1, 1), 24, [u.Id], [1], RevKind.Contract, null, null)).Result;
    }

    private static OtherCostLineDto Other(int categoryId, decimal price, string name = "", int? id = null) => new(id, name, null, price, 0, null, categoryId);

    [Fact]
    public async Task Every_installation_starts_with_the_usual_categories()
    {
        var names = (await _catalog.CategoriesAsync()).Select(c => c.Name).ToList();
        Assert.Equal(["Seyahat", "Demirbaş", "Donanım", "Yazılım lisansı", "Hizmet alımı", "Sarf malzemesi", "Diğer"], names);
    }

    [Fact]
    public async Task Costs_are_added_up_per_category_and_a_line_is_named_by_its_category()
    {
        var r = await _revs.GetAsync(_kaya, _pid, 0);
        await _revs.SaveCostAsync(_kaya, _pid, 0, new SaveCostRequest(r.Version, [], [Other(1, 100_000, "Ankara saha ziyaretleri"), Other(3, 50_000), Other(1, 20_000)]));
        r = await _revs.GetAsync(_kaya, _pid, 0);

        Assert.Equal([1, 3], r.Cost.Categories.Select(c => c.CategoryId));
        Assert.Equal(r.Cost.Other, r.Cost.Categories.Sum(c => c.Cost));
        Assert.True(r.Cost.Categories[0].Cost > 120_000m); // price increase up to the purchase month
        Assert.Equal(["Ankara saha ziyaretleri", "", ""], r.Others.Select(o => o.Name));

        var neg = await _revs.GetNegotiationAsync(_kaya, _pid, 0);
        Assert.Equal(["Seyahat · Ankara saha ziyaretleri", "Donanım", "Seyahat"], neg.Others.Select(o => o.Name));
    }

    [Fact]
    public async Task A_passive_category_is_kept_by_its_lines_but_not_offered_for_new_ones()
    {
        var r = await _revs.GetAsync(_kaya, _pid, 0);
        await _revs.SaveCostAsync(_kaya, _pid, 0, new SaveCostRequest(r.Version, [], [Other(2, 10_000)]));
        await _catalog.UpdateCategoryAsync(Admin, 2, "Demirbaş", active: false);

        r = await _revs.GetAsync(_kaya, _pid, 0);
        // The line that has it can be saved again …
        await _revs.SaveCostAsync(_kaya, _pid, 0, new SaveCostRequest(r.Version, [], [.. r.Others]));
        // … a new line cannot choose it, nor can an unknown category be chosen.
        r = await _revs.GetAsync(_kaya, _pid, 0);
        var ex = await Assert.ThrowsAsync<RevException>(() => _revs.SaveCostAsync(_kaya, _pid, 0, new SaveCostRequest(r.Version, [], [.. r.Others, Other(2, 5_000)])));
        Assert.Equal("\"Demirbaş\" kategorisi artık kullanılmıyor; başka bir kategori seçin.", ex.Message);
        ex = await Assert.ThrowsAsync<RevException>(() => _revs.SaveCostAsync(_kaya, _pid, 0, new SaveCostRequest(r.Version, [], [Other(99, 5_000)])));
        Assert.Equal("Her gider kalemi için bir kategori seçin.", ex.Message);
    }

    [Fact]
    public async Task Admins_add_rename_reorder_and_delete_only_unused_categories()
    {
        var c = await _catalog.AddCategoryAsync(Admin, "  Eğitim ");
        Assert.Equal("Eğitim", c.Name);
        Assert.Equal("Eğitim", (await _catalog.CategoriesAsync()).Last().Name);
        await Assert.ThrowsAsync<CatalogException>(() => _catalog.AddCategoryAsync(Admin, "seyahat"));

        var moved = await _catalog.MoveCategoryAsync(Admin, c.Id, -1);
        Assert.Equal(["Eğitim", "Diğer"], moved.TakeLast(2).Select(x => x.Name));

        await _catalog.UpdateCategoryAsync(Admin, c.Id, "Eğitim ve sertifika", active: true);
        Assert.Contains(await _catalog.CategoriesAsync(), x => x.Name == "Eğitim ve sertifika");

        // Used by a line: cannot be deleted (making it passive is the way); unused: deleted.
        var r = await _revs.GetAsync(_kaya, _pid, 0);
        await _revs.SaveCostAsync(_kaya, _pid, 0, new SaveCostRequest(r.Version, [], [Other(1, 10_000)]));
        var ex = await Assert.ThrowsAsync<CatalogException>(() => _catalog.DeleteCategoryAsync(Admin, 1));
        Assert.StartsWith("\"Seyahat\" 1 gider kaleminde kullanılıyor", ex.Message);
        Assert.Equal(1, (await _catalog.CategoriesAsync()).Single(x => x.Id == 1).Lines);
        await _catalog.DeleteCategoryAsync(Admin, c.Id);
        Assert.DoesNotContain(await _catalog.CategoriesAsync(), x => x.Id == c.Id);
    }

    [Fact]
    public async Task At_least_one_category_stays_in_use()
    {
        foreach (var c in (await _catalog.CategoriesAsync()).Skip(1)) await _catalog.UpdateCategoryAsync(Admin, c.Id, c.Name, active: false);
        var ex = await Assert.ThrowsAsync<CatalogException>(() => _catalog.UpdateCategoryAsync(Admin, 1, "Seyahat", active: false));
        Assert.Equal("En az bir kategori kullanımda kalmalı.", ex.Message);
    }
}
