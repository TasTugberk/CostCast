using CostCast.Domain.Model;
using CostCast.Infrastructure.Documents;
using DocumentFormat.OpenXml.Packaging;

namespace CostCast.Infrastructure.Tests.Documents;

public class OfferLetterTests
{
    // Design's Rev.3: unit costs, other costs and offer (36.879.866 ₺).
    private static readonly List<(string, decimal, decimal)> Units =
        [("Yazılım Geliştirme", 16_707_198.30m, 108m), ("Elektronik Tasarım", 5_373_599.45m, 30m), ("Test ve Doğrulama", 3_700_298.68m, 22m)];
    private const decimal Other = 4_448_301.78m, Offer = 36_879_865.81m;

    private static OfferLetterContent Make(OfferLetterSettings s, string intro = "contract") => OfferLetterComposer.Compose(
        41, "Akıllı Sensör Platformu", "Örnek Müşteri A.Ş.", 3, RevKind.Contract, new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 3),
        new DateOnly(2027, 1, 1), 24, 43m, new DateOnly(2026, 12, 3), Units, Other, 7m, 15m, Offer,
        [("Sözleşme imzalandığında", 30m), ("Fabrika kabul testi tamamlandığında", 40m), ("Saha kabul testi tamamlandığında", 30m)],
        s.Clone(intro));

    [Fact]
    public void Lines_include_shares_and_add_up_to_the_total()
    {
        var c = Make(new OfferLetterSettings());
        Assert.Equal(36_879_866m, c.Total);
        Assert.Equal(4, c.Lines.Count);
        Assert.Equal(c.Total, c.Lines.Sum(l => l.Amount));
        Assert.Equal("otuz altı milyon sekiz yüz yetmiş dokuz bin sekiz yüz altmış altı Türk lirası", c.TotalWords);
        Assert.Equal("TKF-2026-041-R3", c.Number);
        Assert.Equal(c.Total, c.Payments!.Sum(p => p.Amount));
    }

    [Fact]
    public void Shares_can_be_shown_separately()
    {
        var c = Make(new OfferLetterSettings { ShowSharesSeparately = true });
        Assert.Equal(6, c.Lines.Count);
        Assert.Equal("Kurum payı (%7)", c.Lines[4].Name);
        Assert.Equal("Tolerans (%15)", c.Lines[5].Name);
        Assert.Equal(c.Total, c.Lines.Sum(l => l.Amount));
    }

    [Fact]
    public void Sentences_follow_the_rev_kind_and_turkish_suffixes()
    {
        var c = Make(new OfferLetterSettings());
        Assert.StartsWith("1 Aralık 2026 tarihli sözleşme taslağınız (Rev.3)", c.Intro);
        Assert.Contains("projenin Ocak 2027'de başlaması ve 24 ay", c.AssumptionSentence);
        Assert.Equal("Bilgi amaçlı karşılığı 857.671 USD'dir (3 Aralık 2026 tarihli kur: 1 USD = 43,00 TL).", c.UsdSentence);
        Assert.Equal("Ek: Görüşlerimizi içeren sözleşme metni (Rev.3)", c.Attachment);
        Assert.Equal("[İmzalayacak kişi]", c.Signer);

        Assert.StartsWith("Sözleşme metni üzerinde mutabık", Make(new OfferLetterSettings(), "price").Intro);
        Assert.Equal("Ek: Kapsam ve varsayımlar", Make(new OfferLetterSettings(), "spec").Attachment);
        Assert.Null(Make(new OfferLetterSettings { ShowUsd = false }).UsdSentence);
        Assert.Null(Make(new OfferLetterSettings { ShowPaymentPlan = false }).Payments);
    }

    [Fact]
    public void Word_file_opens_and_contains_the_letter()
    {
        var bytes = OfferLetterDocx.Build(Make(new OfferLetterSettings { Signer = "Dr. A. Yılmaz" }));
        using var doc = WordprocessingDocument.Open(new MemoryStream(bytes), false);
        var text = doc.MainDocumentPart!.Document!.Body!.InnerText;
        Assert.Contains("Konu: Akıllı Sensör Platformu projesi fiyat teklifi (Rev.3)", text);
        Assert.Contains("Toplam teklif bedeli: 36.879.866 ₺ (otuz altı milyon", text);
        Assert.Contains("Yazılım Geliştirme", text);
        Assert.Contains("Ödeme planı", text);
        Assert.Contains("Dr. A. Yılmaz", text);
        Assert.Contains("Fiyatlara KDV dahil değildir.", text);
    }

    [Fact]
    public void Amount_in_words_can_be_left_out_of_the_word_file()
    {
        var bytes = OfferLetterDocx.Build(Make(new OfferLetterSettings { ShowAmountInWords = false }));
        using var doc = WordprocessingDocument.Open(new MemoryStream(bytes), false);
        var text = doc.MainDocumentPart!.Document!.Body!.InnerText;
        Assert.Contains("Toplam teklif bedeli: 36.879.866 ₺.", text);
        Assert.DoesNotContain("Türk lirası", text);
    }
}
