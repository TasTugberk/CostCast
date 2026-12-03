using CostCast.Infrastructure.Documents;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;

namespace CostCast.Infrastructure.Tests.Documents;

public class ContractComparisonTests
{
    /// <summary>Builds a .docx; each item is a paragraph (string) or a ready paragraph.</summary>
    public static byte[] Docx(Action<MainDocumentPart>? setup, params object[] paragraphs)
    {
        using var ms = new MemoryStream();
        using (var doc = WordprocessingDocument.Create(ms, WordprocessingDocumentType.Document))
        {
            var main = doc.AddMainDocumentPart();
            setup?.Invoke(main);
            main.Document = new Document(new Body(paragraphs.Select(p => p is Paragraph para ? para : new Paragraph(new Run(new Text((string)p) { Space = SpaceProcessingModeValues.Preserve })))));
        }
        return ms.ToArray();
    }

    public static byte[] Docx(params object[] paragraphs) => Docx(null, paragraphs);

    private static readonly byte[] V1 = Docx(
        "SÖZLEŞME", "Taraflar arasında aşağıdaki şartlarla imzalanmıştır.",
        "MADDE 1 – KONU", "Sensör platformunun geliştirilmesi.",
        "MADDE 5 – KAPSAM",
        "5.1 Yazılım geliştirme yükleniciye aittir.",
        "5.3 Kart tasarımı ve prototip üretimi yükleniciye aittir.",
        "MADDE 9 - KABUL",
        "Kabul, yüklenici tesisinde yapılacak fabrika kabul testi ile tamamlanır.",
        "1) Test planı 30 gün önce verilir.",
        "MADDE 12 – GİZLİLİK", "Taraflar bilgileri gizli tutar.",
        "MADDE 17 – CEZA", "Gecikilen her gün için sözleşme bedelinin binde biri ceza uygulanır.",
        "1.500.000 TL tutarındaki teminat iade edilir.");

    [Fact]
    public void Reads_madde_headings_titles_sub_articles_and_skips_the_preamble()
    {
        var a = ContractText.Extract(V1);

        Assert.Equal(["1", "5", "5.1", "5.3", "9", "12", "17"], a.Select(x => x.No));
        Assert.Equal("KONU", a[0].Title);
        Assert.Equal("Sensör platformunun geliştirilmesi.", a[0].Text);
        Assert.Equal("KABUL", a[4].Title);
        // "1)" inside a MADDE-style contract is a list item, and an amount is not an article number.
        Assert.Contains("1) Test planı 30 gün önce verilir.", a[4].Text);
        Assert.Contains("1.500.000 TL tutarındaki teminat iade edilir.", a[6].Text);
        Assert.Null(a[3].Title);
        Assert.Equal("Kart tasarımı ve prototip üretimi yükleniciye aittir.", a[3].Text);
    }

    [Fact]
    public void Compares_changed_added_removed_and_ignores_formatting_and_renumbering()
    {
        var v2 = Docx(
            "MADDE 1 – KONU", "Sensör   platformunun geliştirilmesi.",                 // only spaces differ
            "MADDE 5 – KAPSAM",
            "5.1 Yazılım geliştirme yükleniciye aittir.",
            "5.3 Kart tasarımı yükleniciye, prototip üretimi müşteriye aittir.",      // changed
            "MADDE 9 – KABUL",                                                         // dash differs only
            "Kabul, yüklenici tesisinde yapılacak fabrika kabul testi ile tamamlanır.",
            "1) Test planı 30 gün önce verilir.",
            "MADDE 13 – GİZLİLİK", "Taraflar bilgileri gizli tutar.",                 // renumbered 12 → 13
            "MADDE 14 – YERLİ MALZEME", "Donanımın en az %60'ı yerli üretim olmalıdır.", // new
            "MADDE 17 – CEZA", "Gecikilen her gün için sözleşme bedelinin binde ikisi ceza uygulanır.",
            "1.500.000 TL tutarındaki teminat iade edilir.");

        var changes = ContractComparer.Compare(ContractText.Extract(V1), ContractText.Extract(v2));

        Assert.Equal(["5.3", "14", "17"], changes.Select(c => c.No));
        Assert.Equal(ArticleChangeKind.Changed, changes[0].Kind);
        Assert.Equal("Kart tasarımı ve prototip üretimi yükleniciye aittir.", changes[0].Before);
        Assert.Equal(ArticleChangeKind.Added, changes[1].Kind);
        Assert.Equal("YERLİ MALZEME", changes[1].Title);
        Assert.Null(changes[1].Before);
        Assert.Contains("binde ikisi", changes[2].After);
    }

    [Fact]
    public void Removed_articles_are_listed()
    {
        var v2 = Docx("MADDE 1 – KONU", "Sensör platformunun geliştirilmesi.");
        var changes = ContractComparer.Compare(ContractText.Extract(V1), ContractText.Extract(v2));
        Assert.All(changes, c => Assert.Equal(ArticleChangeKind.Removed, c.Kind));
        Assert.Equal(6, changes.Count);
    }

    [Fact]
    public void Tracked_changes_are_read_as_accepted()
    {
        var tracked = new Paragraph(
            new Run(new Text("Gecikilen her gün için sözleşme bedelinin binde ") { Space = SpaceProcessingModeValues.Preserve }),
            new DeletedRun(new Run(new DeletedText("biri"))) { Author = "Müşteri", Id = "1" },
            new InsertedRun(new Run(new Text("ikisi"))) { Author = "Müşteri", Id = "2" },
            new Run(new Text(" ceza uygulanır.") { Space = SpaceProcessingModeValues.Preserve }));
        var a = ContractText.Extract(Docx("MADDE 17 – CEZA", tracked));
        Assert.Equal("Gecikilen her gün için sözleşme bedelinin binde ikisi ceza uygulanır.", a.Single().Text);
    }

    [Fact]
    public void Word_automatic_numbering_is_read()
    {
        static Paragraph Numbered(string text, int ilvl) => new(
            new ParagraphProperties(new NumberingProperties(new NumberingLevelReference { Val = ilvl }, new NumberingId { Val = 1 })),
            new Run(new Text(text)));
        static void Numbering(MainDocumentPart main)
        {
            var part = main.AddNewPart<NumberingDefinitionsPart>();
            part.Numbering = new Numbering(
                new AbstractNum(
                    new Level(new StartNumberingValue { Val = 1 }, new NumberingFormat { Val = NumberFormatValues.Decimal }, new LevelText { Val = "MADDE %1 –" }) { LevelIndex = 0 },
                    new Level(new StartNumberingValue { Val = 1 }, new NumberingFormat { Val = NumberFormatValues.Decimal }, new LevelText { Val = "%1.%2" }) { LevelIndex = 1 },
                    new Level(new StartNumberingValue { Val = 1 }, new NumberingFormat { Val = NumberFormatValues.LowerLetter }, new LevelText { Val = "%3)" }) { LevelIndex = 2 })
                { AbstractNumberId = 0 },
                new NumberingInstance(new AbstractNumId { Val = 0 }) { NumberID = 1 });
        }

        var a = ContractText.Extract(Docx(Numbering,
            Numbered("KONU", 0), "Sensör platformu.",
            Numbered("KAPSAM", 0), Numbered("Yazılım yükleniciye aittir.", 1), Numbered("Kartlar yükleniciye aittir.", 1),
            Numbered("ilk alt madde", 2),
            Numbered("ÖDEME", 0)));

        Assert.Equal(["1", "2", "2.1", "2.2", "3"], a.Select(x => x.No));
        Assert.Equal("KAPSAM", a[1].Title);
        Assert.Equal("Kartlar yükleniciye aittir.\nilk alt madde", a[3].Text); // a) items belong to the article above
    }

    [Fact]
    public void A_small_file_that_unpacks_to_a_huge_one_is_refused()
    {
        using var ms = new MemoryStream();
        using (var zip = new System.IO.Compression.ZipArchive(ms, System.IO.Compression.ZipArchiveMode.Create, leaveOpen: true))
        using (var s = zip.CreateEntry("word/document.xml", System.IO.Compression.CompressionLevel.SmallestSize).Open())
        {
            var zeros = new byte[1024 * 1024];
            for (var i = 0; i < 101; i++) s.Write(zeros); // 101 MB of zeros, a few hundred KB packed
        }
        Assert.True(ms.Length < 2 * 1024 * 1024);
        var ex = Assert.Throws<InvalidDataException>(() => ContractText.Extract(ms.ToArray()));
        Assert.Contains("çok büyük", ex.Message);
    }

    [Fact]
    public void A_file_that_is_not_word_is_refused()
    {
        Assert.ThrowsAny<Exception>(() => ContractText.Extract([(byte)'P', (byte)'K', 3, 4]));
    }
}
