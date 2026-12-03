using System.Globalization;
using CostCast.Domain.Formatting;
using CostCast.Domain.Model;
using WordDocument = DocumentFormat.OpenXml.Wordprocessing.Document;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;

namespace CostCast.Infrastructure.Documents;

public sealed record OfferLine(string Name, decimal? PersonMonths, decimal Amount);
public sealed record OfferPayment(string Condition, decimal Percent, decimal Amount);

/// <summary>Everything the offer letter says. The screen preview and the Word file are both made from this.</summary>
public sealed record OfferLetterContent(
    string Number, DateOnly Date, string Subject, string Addressee, string Intro,
    List<OfferLine> Lines, bool ShowPersonMonths, decimal Total, string TotalWords, string? UsdSentence, bool ShowVat,
    string AssumptionSentence, List<OfferPayment>? Payments, int ValidityDays, string Signer, string Attachment, bool ShowWords = true);

public static class OfferLetterComposer
{
    private static readonly CultureInfo Tr = CultureInfo.GetCultureInfo("tr-TR");

    public static string Tl(decimal v) => Math.Round(v, MidpointRounding.AwayFromZero).ToString("#,0", Tr);

    /// <summary>Builds the letter's content from a Rev's numbers and settings.</summary>
    public static OfferLetterContent Compose(int projectId, string projectName, string client, int revNumber, RevKind kind, DateOnly? receivedOn,
        DateOnly today, DateOnly projectStart, int durationMonths, decimal usdRate, DateOnly usdRateDate,
        IReadOnlyList<(string Unit, decimal Cost, decimal PersonMonths)> units, decimal otherCost,
        decimal kurumPayiPercent, decimal tolerancePercent, decimal offer,
        IReadOnlyList<(string Condition, decimal Percent)> paymentPlan, OfferLetterSettings s)
    {
        var total = Math.Round(offer, MidpointRounding.AwayFromZero);
        var lines = new List<OfferLine>();
        var raw = units.Select(u => (u.Unit, (decimal?)u.PersonMonths, u.Cost)).ToList();
        if (otherCost > 0) raw.Add(("Malzeme, teçhizat, seyahat ve hizmet alımları", null, otherCost));

        if (s.ShowSharesSeparately)
        {
            lines.AddRange(raw.Select(r => new OfferLine(r.Item1, r.Item2, Math.Round(r.Item3, MidpointRounding.AwayFromZero))));
            var cost = raw.Sum(r => r.Item3);
            lines.Add(new OfferLine($"Kurum payı (%{kurumPayiPercent.ToString("0.##", Tr)})", null, Math.Round(cost * kurumPayiPercent / 100m, MidpointRounding.AwayFromZero)));
            lines.Add(new OfferLine($"Tolerans (%{tolerancePercent.ToString("0.##", Tr)})", null, Math.Round(cost * tolerancePercent / 100m, MidpointRounding.AwayFromZero)));
        }
        else
        {
            // Shares are spread over the lines in proportion to their cost.
            var factor = 1m + (kurumPayiPercent + tolerancePercent) / 100m;
            lines.AddRange(raw.Select(r => new OfferLine(r.Item1, r.Item2, Math.Round(r.Item3 * factor, MidpointRounding.AwayFromZero))));
        }
        // Rounded lines must add up to the rounded total: put the difference on the largest line.
        if (lines.Count > 0)
        {
            var diff = total - lines.Sum(l => l.Amount);
            if (diff != 0)
            {
                var i = lines.IndexOf(lines.MaxBy(l => l.Amount)!);
                lines[i] = lines[i] with { Amount = lines[i].Amount + diff };
            }
        }

        var intro = s.Intro switch
        {
            "price" => "Sözleşme metni üzerinde mutabık kalınan hususlar korunarak, görüşmelerimiz doğrultusunda güncellenen fiyat teklifimiz aşağıdadır.",
            "spec" => "Tarafımıza iletilen teknik şartname incelenmiş olup, şartnamede tanımlanan kapsam için fiyat teklifimiz aşağıdadır. Sözleşme taslağı iletildiğinde teklifimiz buna göre gözden geçirilecektir.",
            _ => $"{(receivedOn ?? today).ToString("d MMMM yyyy", Tr)} tarihli sözleşme taslağınız (Rev.{revNumber}) incelenmiştir. Görüşlerimizi içeren sözleşme metni ekte sunulmuş olup, proje için fiyat teklifimiz aşağıdadır."
        };
        var startText = projectStart.ToString("MMMM yyyy", Tr);
        var assumption = $"Fiyatlar, projenin {startText}'{TurkishSuffix.Locative(projectStart.Year)} başlaması ve {durationMonths} ay sürmesi varsayımıyla, bu süre boyunca öngörülen maaş ve fiyat artışlarını içermektedir. Başlangıç gecikirse fiyatlar güncellenir.";
        var usd = s.ShowUsd && usdRate > 0
            ? $"Bilgi amaçlı karşılığı {Tl(total / usdRate)} USD'dir ({usdRateDate.ToString("d MMMM yyyy", Tr)} tarihli kur: 1 USD = {usdRate.ToString("#,0.00##", Tr)} TL)."
            : null;
        var payments = s.ShowPaymentPlan
            ? paymentPlan.Select(p => new OfferPayment(p.Condition, p.Percent, Math.Round(total * p.Percent / 100m, MidpointRounding.AwayFromZero))).ToList()
            : null;
        var attachment = s.Intro switch
        {
            "spec" => "Ek: Kapsam ve varsayımlar",
            "price" => "Ek: Güncellenmiş maliyet dökümü",
            _ => $"Ek: Görüşlerimizi içeren sözleşme metni (Rev.{revNumber})"
        };

        return new OfferLetterContent(
            $"TKF-{today.Year}-{projectId:000}-R{revNumber}", today, $"{projectName} projesi fiyat teklifi (Rev.{revNumber})", $"{client} yetkililerine,",
            intro, s.ShowTable ? lines : [], s.ShowPersonMonths, total, TurkishWords.Lira(total), usd, s.ShowVatNote, assumption, payments,
            s.ValidityDays, string.IsNullOrWhiteSpace(s.Signer) ? "[İmzalayacak kişi]" : s.Signer, attachment, s.ShowAmountInWords);
    }
}

/// <summary>Writes the offer letter as .docx with the OpenXML SDK (built-in layout until the institution's template is provided).</summary>
public static class OfferLetterDocx
{
    private const string Font = "Calibri";

    public static byte[] Build(OfferLetterContent c)
    {
        using var ms = new MemoryStream();
        using (var doc = WordprocessingDocument.Create(ms, WordprocessingDocumentType.Document))
        {
            var main = doc.AddMainDocumentPart();
            var body = new Body();
            main.Document = new WordDocument(body);

            body.Append(Table([["[Kurum adı] · [Enstitü / birim adı]", $"Tarih: {c.Date.ToString("d MMMM yyyy", CultureInfo.GetCultureInfo("tr-TR"))}\nSayı: {c.Number}"]], header: false, borders: false, rightAlign: [false, true]));
            body.Append(P(""));
            body.Append(P("Konu: " + c.Subject, bold: true));
            body.Append(P(c.Addressee, bold: true));
            body.Append(P(c.Intro));

            if (c.Lines.Count > 0)
            {
                var rows = new List<string[]> { c.ShowPersonMonths ? ["İş kalemi", "Adam-ay", "Tutar (₺)"] : ["İş kalemi", "Tutar (₺)"] };
                foreach (var l in c.Lines)
                    rows.Add(c.ShowPersonMonths ? [l.Name, l.PersonMonths is { } pm ? pm.ToString("0.#", CultureInfo.GetCultureInfo("tr-TR")) : "—", OfferLetterComposer.Tl(l.Amount)] : [l.Name, OfferLetterComposer.Tl(l.Amount)]);
                var pmSum = c.Lines.Sum(l => l.PersonMonths ?? 0);
                rows.Add(c.ShowPersonMonths ? ["Toplam", pmSum.ToString("0.#", CultureInfo.GetCultureInfo("tr-TR")), OfferLetterComposer.Tl(c.Total)] : ["Toplam", OfferLetterComposer.Tl(c.Total)]);
                body.Append(Table(rows, header: true, borders: true, rightAlign: c.ShowPersonMonths ? [false, true, true] : [false, true], boldLast: true));
                body.Append(P(""));
            }

            var total = $"Toplam teklif bedeli: {OfferLetterComposer.Tl(c.Total)} ₺" + (c.ShowWords ? $" ({c.TotalWords})" : "") + ".";
            if (c.UsdSentence is not null) total += " " + c.UsdSentence;
            if (c.ShowVat) total += " Fiyatlara KDV dahil değildir.";
            body.Append(P(total, bold: false));
            body.Append(P(c.AssumptionSentence));

            if (c.Payments is { Count: > 0 })
            {
                body.Append(P("Ödeme planı", bold: true));
                body.Append(Table(c.Payments.Select(p => new[] { p.Condition, "%" + p.Percent.ToString("0.##", CultureInfo.GetCultureInfo("tr-TR")), OfferLetterComposer.Tl(p.Amount) + " ₺" }).ToList(),
                    header: false, borders: true, rightAlign: [false, true, true]));
                body.Append(P(""));
            }

            body.Append(P($"Bu teklif, düzenlendiği tarihten itibaren {c.ValidityDays} gün geçerlidir."));
            body.Append(P("Saygılarımızla,"));
            body.Append(P(""));
            body.Append(P(c.Signer, bold: true, right: true));
            body.Append(P("İmza", right: true, size: 18));
            body.Append(P(""));
            body.Append(P(c.Attachment, size: 18));
            body.Append(new SectionProperties(new PageMargin { Top = 1417, Bottom = 1417, Left = 1417, Right = 1417 }));
            main.Document.Save();
        }
        return ms.ToArray();
    }

    private static Paragraph P(string text, bool bold = false, bool right = false, int size = 22)
    {
        var props = new ParagraphProperties(new SpacingBetweenLines { After = "120", Line = "276", LineRule = LineSpacingRuleValues.Auto });
        if (right) props.Append(new Justification { Val = JustificationValues.Right });
        var p = new Paragraph(props);
        var lines = text.Split('\n');
        for (var i = 0; i < lines.Length; i++)
        {
            var rp = new RunProperties(new RunFonts { Ascii = Font, HighAnsi = Font, ComplexScript = Font }, new FontSize { Val = size.ToString() });
            if (bold) rp.Append(new Bold());
            var run = new Run(rp, new Text(lines[i]) { Space = SpaceProcessingModeValues.Preserve });
            if (i > 0) run.PrependChild(new Break());
            p.Append(run);
        }
        return p;
    }

    private static Table Table(List<string[]> rows, bool header, bool borders, bool[] rightAlign, bool boldLast = false)
    {
        var t = new Table();
        var props = new TableProperties(new TableWidth { Width = "5000", Type = TableWidthUnitValues.Pct });
        if (borders)
            props.Append(new TableBorders(
                new TopBorder { Val = BorderValues.Single, Size = 4, Color = "9CA3AF" }, new BottomBorder { Val = BorderValues.Single, Size = 4, Color = "9CA3AF" },
                new LeftBorder { Val = BorderValues.Single, Size = 4, Color = "9CA3AF" }, new RightBorder { Val = BorderValues.Single, Size = 4, Color = "9CA3AF" },
                new InsideHorizontalBorder { Val = BorderValues.Single, Size = 4, Color = "9CA3AF" }, new InsideVerticalBorder { Val = BorderValues.Single, Size = 4, Color = "9CA3AF" }));
        t.Append(props);
        for (var r = 0; r < rows.Count; r++)
        {
            var tr = new TableRow();
            for (var c = 0; c < rows[r].Length; c++)
            {
                var bold = (header && r == 0) || (boldLast && r == rows.Count - 1);
                var para = P(rows[r][c], bold: bold, right: rightAlign[c]);
                var cellProps = new TableCellProperties(new TableCellWidth { Type = TableWidthUnitValues.Auto });
                if (header && r == 0) cellProps.Append(new Shading { Val = ShadingPatternValues.Clear, Fill = "F3F4F6" });
                tr.Append(new TableCell(cellProps, para));
            }
            t.Append(tr);
        }
        return t;
    }
}
