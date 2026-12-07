using CostCast.Domain.Formatting;

namespace CostCast.Domain.Tests.Formatting;

public class TurkishWordsTests
{
    [Theory]
    [InlineData(0, "sıfır")]
    [InlineData(7, "yedi")]
    [InlineData(10, "on")]
    [InlineData(100, "yüz")]
    [InlineData(101, "yüz bir")]
    [InlineData(1000, "bin")]
    [InlineData(1001, "bin bir")]
    [InlineData(2000, "iki bin")]
    [InlineData(100_000, "yüz bin")]
    [InlineData(1_000_000, "bir milyon")]
    [InlineData(1_001_000, "bir milyon bin")]
    [InlineData(36_879_866, "otuz altı milyon sekiz yüz yetmiş dokuz bin sekiz yüz altmış altı")]
    [InlineData(2_000_000_005, "iki milyar beş")]
    public void Writes_numbers(long n, string expected) => Assert.Equal(expected, TurkishWords.Write(n));

    [Fact]
    public void Writes_lira_rounded() =>
        Assert.Equal("otuz altı milyon sekiz yüz yetmiş dokuz bin sekiz yüz altmış altı Türk lirası", TurkishWords.Lira(36_879_865.6m));

    [Fact]
    public void Writes_dollars_rounded() =>
        Assert.Equal("sekiz yüz elli yedi bin altı yüz yetmiş bir ABD doları", TurkishWords.Dollars(857_671.3m));
}
