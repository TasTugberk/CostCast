using CostCast.Domain.Model;
using Microsoft.EntityFrameworkCore;

namespace CostCast.Infrastructure.Data;

/// <summary>Reference data every installation starts with: the five predefined titles, units, the current title-cost table and defaults.</summary>
internal static class Seed
{
    // 3 Aralık 2026 00:00 Türkiye saati, stored in UTC.
    private static readonly DateTimeOffset At = new(2026, 12, 2, 21, 0, 0, TimeSpan.Zero);

    public static void Apply(ModelBuilder b)
    {
        b.Entity<Title>().HasData(
            new Title { Id = 1, Name = "Araştırmacı", Predefined = true, SortOrder = 1 },
            new Title { Id = 2, Name = "Uzman Araştırmacı", Predefined = true, SortOrder = 2 },
            new Title { Id = 3, Name = "Kıdemli Uzman Araştırmacı", Predefined = true, SortOrder = 3 },
            new Title { Id = 4, Name = "Başuzman Araştırmacı", Predefined = true, SortOrder = 4 },
            new Title { Id = 5, Name = "Kıdemli Başuzman Araştırmacı", Predefined = true, SortOrder = 5 });

        b.Entity<Unit>().HasData(
            new Unit { Id = 1, Name = "Yazılım Geliştirme" },
            new Unit { Id = 2, Name = "Elektronik Tasarım" },
            new Unit { Id = 3, Name = "Mekanik Tasarım" },
            new Unit { Id = 4, Name = "Test ve Doğrulama" });

        // Diğer gider kategorileri; admins add, rename or retire them. "Diğer" takes lines that fit no other category.
        b.Entity<OtherCostCategory>().HasData(
            new OtherCostCategory { Id = 1, Name = "Seyahat", SortOrder = 1 },
            new OtherCostCategory { Id = 2, Name = "Demirbaş", SortOrder = 2 },
            new OtherCostCategory { Id = 3, Name = "Donanım", SortOrder = 3 },
            new OtherCostCategory { Id = 4, Name = "Yazılım lisansı", SortOrder = 4 },
            new OtherCostCategory { Id = 5, Name = "Hizmet alımı", SortOrder = 5 },
            new OtherCostCategory { Id = 6, Name = "Sarf malzemesi", SortOrder = 6 },
            new OtherCostCategory { Id = 7, Name = "Diğer", SortOrder = 7 });

        // Current table (1 Temmuz 2026), in TL like every table saved before the switch to USD. Newer tables are USD.
        // A new installation does not keep it in TL: migration NewInstallsStartInUsd converts it to USD while no Rev exists.
        b.Entity<TitleCostTable>().HasData(new TitleCostTable { Id = 1, EffectiveFrom = new DateOnly(2026, 7, 1), SavedAt = At, Currency = Currencies.Try });
        b.Entity<TitleCostEntry>().HasData(
            new TitleCostEntry { Id = 1, TableId = 1, TitleId = 1, MonthlyCost = 95_000m },
            new TitleCostEntry { Id = 2, TableId = 1, TitleId = 2, MonthlyCost = 118_000m },
            new TitleCostEntry { Id = 3, TableId = 1, TitleId = 3, MonthlyCost = 142_000m },
            new TitleCostEntry { Id = 4, TableId = 1, TitleId = 4, MonthlyCost = 168_000m },
            new TitleCostEntry { Id = 5, TableId = 1, TitleId = 5, MonthlyCost = 196_000m });

        b.Entity<AppSettings>().HasData(new AppSettings
        {
            Id = 1, SalaryRaises = Domain.Costing.RaiseSchedule.Default, PriceIncreasePercent = 30m, KurumPayiPercent = 7m, TolerancePercent = 15m,
            UsdRate = 43m, UsdRateDate = new DateOnly(2026, 12, 3)
        });
    }
}
