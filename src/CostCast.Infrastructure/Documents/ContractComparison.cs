using System.Text;
using System.Text.RegularExpressions;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;

namespace CostCast.Infrastructure.Documents;

/// <summary>An article ("Madde 5.3") of a Word contract: its number, a short title if it has one, and its text.</summary>
public sealed record Article(string No, string? Title, string Text);

public enum ArticleChangeKind { Changed, Added, Removed }

public sealed record ArticleChange(ArticleChangeKind Kind, string No, string? Title, string? Before, string? After);

/// <summary>
/// Reads the articles of a .docx contract. Headings are recognised in the forms Turkish contracts use:
/// "MADDE 5 – KAPSAM", "Madde 5.3", "5.3." / "5.3 …" and Word's automatic numbering (1., 1.1, "Madde %1").
/// Tracked changes are read as accepted: inserted text counts, deleted text does not.
/// </summary>
public static partial class ContractText
{
    [GeneratedRegex(@"^\s*MADDE\s+(\d+(?:\.\d+)*)\s*[-–—:.)]*\s*(.*)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex MaddeHeading();

    // Sub-levels have 1–2 digits, so amounts like "1.500.000 TL" are not taken for article numbers.
    [GeneratedRegex(@"^\s*(\d{1,3}(?:\.\d{1,2})+)\.?\s+(\S.*)$")]
    private static partial Regex MultiLevelHeading();

    [GeneratedRegex(@"^\s*(\d{1,3})[.)]\s+(\S.*)$")]
    private static partial Regex SingleLevelHeading();

    [GeneratedRegex(@"\d+(?:\.\d+)*")]
    private static partial Regex Number();

    /// <summary>Largest unpacked size read from a .docx (a small file that unpacks to gigabytes would exhaust memory).</summary>
    public const long MaxUnpackedBytes = 100L * 1024 * 1024;

    public static List<Article> Extract(byte[] docx)
    {
        using (var zip = new System.IO.Compression.ZipArchive(new MemoryStream(docx), System.IO.Compression.ZipArchiveMode.Read))
            if (zip.Entries.Sum(e => e.Length) > MaxUnpackedBytes)
                throw new InvalidDataException("Word dosyası açıldığında çok büyük; karşılaştırma yapılmadı.");
        using var ms = new MemoryStream(docx);
        using var doc = WordprocessingDocument.Open(ms, false);
        var body = doc.MainDocumentPart?.Document?.Body ?? throw new InvalidDataException("Word belgesinin gövdesi yok.");
        var numbering = new AutoNumbering(doc.MainDocumentPart!);

        // Numbers must be advanced for every paragraph in order, so read all paragraphs first.
        var paragraphs = body.Descendants<Paragraph>().Select(p => (Label: numbering.Next(p), Text: Normalize(TextOf(p)))).Where(p => p.Text.Length > 0).ToList();
        // In a "MADDE 5 – …" contract, a plain "1." / "1)" is a list inside an article, not an article.
        var maddeStyle = paragraphs.Any(p => MaddeHeading().IsMatch(p.Text) || (p.Label?.Contains("madde", StringComparison.OrdinalIgnoreCase) ?? false));

        var articles = new List<(string No, string? Title, List<string> Lines)>();
        foreach (var (label, text) in paragraphs)
        {
            string? no = null, rest = null;
            if (label is not null && Number().Match(label) is { Success: true } m
                && (!maddeStyle || m.Value.Contains('.') || label.Contains("madde", StringComparison.OrdinalIgnoreCase)))
            {
                no = m.Value;
                // "Madde %1" style numbering may also be typed as text; don't count it twice.
                var typed = MaddeHeading().Match(text);
                rest = typed.Success && typed.Groups[1].Value == no ? typed.Groups[2].Value : text;
            }
            else if (MaddeHeading().Match(text) is { Success: true } h) (no, rest) = (h.Groups[1].Value, h.Groups[2].Value);
            else if (MultiLevelHeading().Match(text) is { Success: true } ml) (no, rest) = (ml.Groups[1].Value, ml.Groups[2].Value);
            else if (!maddeStyle && SingleLevelHeading().Match(text) is { Success: true } sl) (no, rest) = (sl.Groups[1].Value, sl.Groups[2].Value);

            if (no is null)
            {
                if (articles.Count > 0) articles[^1].Lines.Add(text); // body text of the current article; the preamble is skipped
                continue;
            }
            rest = rest!.Trim();
            // A short heading without a full stop is a title ("KAPSAM", "Kabul testleri"); otherwise it is the article text.
            var isTitle = rest.Length is > 0 and <= 60 && !rest.EndsWith('.') && !rest.EndsWith(':');
            articles.Add((Unique(no, articles.Select(a => a.No)), isTitle ? rest : null, isTitle || rest.Length == 0 ? [] : [rest]));
        }
        return articles.Select(a => new Article(a.No, a.Title, string.Join("\n", a.Lines))).ToList();
    }

    /// <summary>The same number twice (a restarted list) gets a suffix so both are kept: "3", "3 (2)".</summary>
    private static string Unique(string no, IEnumerable<string> existing)
    {
        var set = existing.ToHashSet();
        if (!set.Contains(no)) return no;
        for (var i = 2; ; i++) if (!set.Contains($"{no} ({i})")) return $"{no} ({i})";
    }

    /// <summary>Visible text of a paragraph with tracked changes accepted (w:delText is not a Text element).</summary>
    private static string TextOf(Paragraph p)
    {
        var sb = new StringBuilder();
        foreach (var e in p.Descendants())
        {
            if (e is Text t) sb.Append(t.Text);
            else if (e is TabChar) sb.Append(' ');
            else if (e is Break) sb.Append(' ');
        }
        return sb.ToString();
    }

    /// <summary>Whitespace collapsed and typographic quotes/dashes unified, so formatting-only edits don't count as changes.</summary>
    public static string Normalize(string s)
    {
        var sb = new StringBuilder(s.Length);
        var space = false;
        foreach (var ch in s)
        {
            var c = ch switch { '‘' or '’' => '\'', '“' or '”' => '"', '–' or '—' => '-', ' ' => ' ', _ => ch };
            if (char.IsWhiteSpace(c)) { space = sb.Length > 0; continue; }
            if (space) { sb.Append(' '); space = false; }
            sb.Append(c);
        }
        return sb.ToString();
    }

    /// <summary>Word's automatic list numbers (numPr on the paragraph or its style), rendered with each level's text, e.g. "Madde %1", "%1.%2".</summary>
    private sealed class AutoNumbering
    {
        private readonly Dictionary<int, int> _numToAbstract = [];
        private readonly Dictionary<int, Dictionary<int, int>> _startOverrides = [];
        private readonly Dictionary<int, Level[]> _levels = [];
        private readonly Dictionary<string, (int NumId, int Ilvl)> _styleNumbering = [];
        private readonly Dictionary<int, int[]> _counters = [];
        private readonly HashSet<int> _seenNums = [];

        private sealed record Level(string Format, string Text, int Start);

        public AutoNumbering(MainDocumentPart main)
        {
            var n = main.NumberingDefinitionsPart?.Numbering;
            if (n is not null)
            {
                foreach (var a in n.Elements<AbstractNum>())
                {
                    var levels = new Level[9];
                    foreach (var l in a.Elements<DocumentFormat.OpenXml.Wordprocessing.Level>())
                    {
                        var i = l.LevelIndex?.Value ?? 0;
                        if (i is < 0 or > 8) continue;
                        levels[i] = new Level(l.NumberingFormat?.Val?.ToString() ?? "decimal", l.LevelText?.Val?.Value ?? "", l.StartNumberingValue?.Val?.Value ?? 1);
                    }
                    _levels[a.AbstractNumberId?.Value ?? 0] = levels;
                }
                foreach (var num in n.Elements<NumberingInstance>())
                {
                    var id = num.NumberID?.Value ?? 0;
                    _numToAbstract[id] = num.AbstractNumId?.Val?.Value ?? 0;
                    foreach (var o in num.Elements<LevelOverride>())
                        if (o.StartOverrideNumberingValue?.Val?.Value is { } start)
                            (_startOverrides.TryGetValue(id, out var d) ? d : _startOverrides[id] = [])[o.LevelIndex?.Value ?? 0] = start;
                }
            }
            foreach (var s in main.StyleDefinitionsPart?.Styles?.Elements<Style>() ?? [])
                if (s.StyleId?.Value is { } sid && s.StyleParagraphProperties?.NumberingProperties is { } np && np.NumberingId?.Val?.Value is { } nid)
                    _styleNumbering[sid] = (nid, np.NumberingLevelReference?.Val?.Value ?? 0);
        }

        /// <summary>Advances the counters for this paragraph and returns its label, or null when it is not a numbered (decimal) item.</summary>
        public string? Next(Paragraph p)
        {
            var pPr = p.ParagraphProperties;
            int? numId = pPr?.NumberingProperties?.NumberingId?.Val?.Value;
            int ilvl = pPr?.NumberingProperties?.NumberingLevelReference?.Val?.Value ?? 0;
            if (numId is null && pPr?.ParagraphStyleId?.Val?.Value is { } style && _styleNumbering.TryGetValue(style, out var sn))
                (numId, ilvl) = (sn.NumId, pPr.NumberingProperties?.NumberingLevelReference?.Val?.Value ?? sn.Ilvl);
            if (numId is not { } id || id == 0 || !_numToAbstract.TryGetValue(id, out var abs) || !_levels.TryGetValue(abs, out var levels)) return null;
            if (ilvl is < 0 or > 8 || levels[ilvl] is null) return null;

            // Lists sharing an abstract definition continue counting, unless a list restarts with a start override.
            var counters = _counters.TryGetValue(abs, out var c) ? c : _counters[abs] = Enumerable.Range(0, 9).Select(i => (levels[i]?.Start ?? 1) - 1).ToArray();
            if (_seenNums.Add(id) && _startOverrides.TryGetValue(id, out var overrides))
                foreach (var (lvl, start) in overrides) if (lvl is >= 0 and <= 8) counters[lvl] = start - 1;
            counters[ilvl]++;
            for (var i = ilvl + 1; i < 9; i++) counters[i] = (levels[i]?.Start ?? 1) - 1;

            var level = levels[ilvl];
            if (level.Format != "decimal") return null; // bullets and a), b) items are body text, not articles
            var label = level.Text;
            for (var i = 0; i <= ilvl; i++) label = label.Replace("%" + (i + 1), counters[i].ToString());
            return label;
        }
    }
}

/// <summary>Article-by-article differences between two versions of a contract.</summary>
public static class ContractComparer
{
    public static List<ArticleChange> Compare(IReadOnlyList<Article> before, IReadOnlyList<Article> after)
    {
        var b = before.ToDictionary(a => a.No);
        var a2 = after.ToDictionary(a => a.No);
        var changes = new List<ArticleChange>();
        foreach (var x in after)
        {
            if (!b.TryGetValue(x.No, out var old)) changes.Add(new(ArticleChangeKind.Added, x.No, x.Title, null, Full(x)));
            else if (Key(old) != Key(x)) changes.Add(new(ArticleChangeKind.Changed, x.No, x.Title ?? old.Title, Full(old), Full(x)));
        }
        foreach (var x in before.Where(x => !a2.ContainsKey(x.No))) changes.Add(new(ArticleChangeKind.Removed, x.No, x.Title, Full(x), null));

        // Renumbered but unchanged articles ("Madde 7" became "Madde 8"): an added and a removed article with the same
        // text are a move, not a content change.
        foreach (var added in changes.Where(c => c.Kind == ArticleChangeKind.Added).ToList())
        {
            var twin = changes.FirstOrDefault(c => c.Kind == ArticleChangeKind.Removed && Body(c.Before) == Body(added.After) && Body(c.Before).Length > 0);
            if (twin is not null) { changes.Remove(added); changes.Remove(twin); }
        }
        return changes.OrderBy(c => SortKey(c.No)).ToList();
    }

    private static string Full(Article a) => a.Text.Length > 0 ? a.Text : a.Title ?? "";
    private static string Key(Article a) => ContractText.Normalize((a.Title ?? "") + "\n" + a.Text).ToLowerInvariant();
    private static string Body(string? s) => ContractText.Normalize(s ?? "").ToLowerInvariant();

    /// <summary>"5.10" after "5.9", "14" after "9".</summary>
    private static string SortKey(string no) =>
        string.Join(".", no.Split(' ')[0].Split('.').Select(p => int.TryParse(p, out var n) ? n.ToString("D4") : p));
}
