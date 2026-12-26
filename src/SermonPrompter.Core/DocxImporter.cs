using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;

namespace SermonPrompter.Core;

public sealed class DocxImporter
{
    private readonly SermonDocument _output = new();
    private readonly HashSet<string> _notes = [];
    private readonly Dictionary<string, Style> _styles;
    private readonly Numbering? _numbering;
    private readonly Dictionary<(int Num, int Level), int> _counters = [];
    private List<TextRun> _carried = [];

    public static (SermonDocument, IReadOnlyList<string>) Import(string path)
    {
        // Share access so this works while the document is still open in Word.
        using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        var copy = new MemoryStream();
        file.CopyTo(copy);
        copy.Position = 0;
        return Import(copy);
    }

    public static (SermonDocument, IReadOnlyList<string>) Import(Stream stream)
    {
        using var package = WordprocessingDocument.Open(stream, false);
        var main = package.MainDocumentPart ?? throw new InvalidDataException("This Word file has no document text.");
        var importer = new DocxImporter(main);
        if (main.Document?.Body is { } body) importer.AddBlocks(body);
        importer.FlushCarried();
        importer.NoteOtherParts(main);
        return (importer._output.Normalize(), importer._notes.Order().ToList());
    }

    private DocxImporter(MainDocumentPart main)
    {
        _styles = (main.StyleDefinitionsPart?.Styles?.Elements<Style>() ?? [])
            .Where(s => s.StyleId?.Value != null).GroupBy(s => s.StyleId!.Value!).ToDictionary(g => g.Key, g => g.First());
        _numbering = main.NumberingDefinitionsPart?.Numbering;
    }

    private void NoteOtherParts(MainDocumentPart main)
    {
        if (main.WordprocessingCommentsPart?.Comments?.HasChildren == true) _notes.Add("comments");
        if (main.HeaderParts.Any(p => !string.IsNullOrWhiteSpace(p.Header?.InnerText))
            || main.FooterParts.Any(p => !string.IsNullOrWhiteSpace(p.Footer?.InnerText))) _notes.Add("headers and footers");
    }

    private void AddBlocks(OpenXmlElement parent)
    {
        foreach (var element in parent.ChildElements)
        {
            switch (element)
            {
                case Paragraph paragraph: AddParagraph(paragraph); break;
                case Table table: AddTable(table); break;
                case DeletedRun or MoveFromRun: break;
                default: if (element.HasChildren) AddBlocks(element); break;
            }
        }
    }

    private void AddTable(Table table)
    {
        FlushCarried();
        _notes.Add("table layout (kept as plain text)");
        foreach (var row in table.Elements<TableRow>())
        {
            var runs = new List<TextRun>();
            foreach (var cell in row.Descendants<TableCell>().Where(c => c.Ancestors<TableRow>().First() == row))
            {
                if (runs.Count > 0) runs.Add(new TextRun(" | "));
                bool first = true;
                foreach (var paragraph in cell.Descendants<Paragraph>())
                {
                    if (!first) runs.Add(new TextRun(" "));
                    first = false;
                    Collect(paragraph, paragraph, runs, false);
                }
            }
            _output.Blocks.Add(new Block { Runs = runs });
        }
    }

    private void AddParagraph(Paragraph paragraph)
    {
        var properties = paragraph.ParagraphProperties;
        var block = new Block();
        int? heading = HeadingLevel(paragraph);
        var list = heading == null ? ListInfo(paragraph) : null;
        if (heading is { } level)
        {
            block.Kind = BlockKind.Heading;
            block.Level = level;
        }
        else if (list != null) block.Kind = BlockKind.ListItem;
        else if (StyleChain(properties?.ParagraphStyleId?.Val?.Value).Any(s => NameOf(s).Contains("quote")))
            block.Kind = BlockKind.Quote;

        block.Runs.AddRange(_carried);
        _carried = [];
        // Heading and quote styles have their own look here, so their built-in bold/italic isn't copied.
        Collect(paragraph, paragraph, block.Runs, block.Kind is BlockKind.Heading or BlockKind.Quote);

        // A tracked deletion of the paragraph mark joins this paragraph to the next.
        if (properties?.ParagraphMarkRunProperties?.GetFirstChild<Deleted>() != null)
        {
            _carried = block.Runs;
            return;
        }
        if (list is { } l && !string.IsNullOrWhiteSpace(block.Text))
        {
            block.Level = l.Level;
            block.Ordered = l.Ordered;
            block.Number = l.Ordered ? NextNumber(l.NumId, l.Level) : 0;
        }
        _output.Blocks.Add(block);
    }

    private void FlushCarried()
    {
        if (_carried.Count > 0) _output.Blocks.Add(new Block { Runs = _carried });
        _carried = [];
    }

    private void Collect(OpenXmlElement parent, Paragraph paragraph, List<TextRun> runs, bool ignoreParagraphStyle)
    {
        foreach (var element in parent.ChildElements)
        {
            switch (element)
            {
                case ParagraphProperties or DeletedRun or MoveFromRun: break;
                case Run run: AddRun(run, paragraph, runs, ignoreParagraphStyle); break;
                case OpenXmlElement when element.LocalName == "oMath" || element.LocalName == "oMathPara": _notes.Add("equations"); break;
                default: if (element.HasChildren) Collect(element, paragraph, runs, ignoreParagraphStyle); break;
            }
        }
    }

    private void AddRun(Run run, Paragraph paragraph, List<TextRun> runs, bool ignoreParagraphStyle)
    {
        var sources = new List<OpenXmlElement?> { run.RunProperties };
        sources.AddRange(StyleChain(run.RunProperties?.RunStyle?.Val?.Value).Select(s => s.StyleRunProperties));
        if (!ignoreParagraphStyle)
            sources.AddRange(StyleChain(paragraph.ParagraphProperties?.ParagraphStyleId?.Val?.Value ?? DefaultParagraphStyle)
                .Select(s => s.StyleRunProperties));

        if (IsOn<Vanish>(sources)) return;
        var underline = First<Underline>(sources);
        var format = new TextFormat(IsOn<Bold>(sources), IsOn<Italic>(sources),
            underline != null && underline.Val?.Value != UnderlineValues.None, HighlightOf(sources));

        foreach (var child in run.ChildElements)
        {
            switch (child)
            {
                case Text text: runs.Add(new TextRun(text.Text, format)); break;
                case TabChar: runs.Add(new TextRun(" ", format)); break;
                case NoBreakHyphen: runs.Add(new TextRun("-", format)); break;
                case Break b when b.Type == null || b.Type.Value == BreakValues.TextWrapping: runs.Add(new TextRun("\n", format)); break;
                case CarriageReturn: runs.Add(new TextRun("\n", format)); break;
                case FootnoteReference or EndnoteReference: _notes.Add("footnotes"); break;
                case SymbolChar: _notes.Add("special symbols"); break;
                default:
                    if (child.LocalName is "drawing" or "pict" or "object" or "AlternateContent")
                        _notes.Add(child.Descendants().Any(d => d.LocalName == "txbxContent") ? "text boxes" : "images");
                    break;
            }
        }
    }

    private string? DefaultParagraphStyle => _styles.Values
        .FirstOrDefault(s => s.Type?.Value == StyleValues.Paragraph && s.Default?.Value == true)?.StyleId?.Value;

    private IEnumerable<Style> StyleChain(string? id)
    {
        for (int guard = 0; id != null && guard < 20 && _styles.TryGetValue(id, out var style); guard++)
        {
            yield return style;
            id = style.BasedOn?.Val?.Value;
        }
    }

    private static string NameOf(Style style) => (style.StyleName?.Val?.Value ?? style.StyleId?.Value ?? "").ToLowerInvariant();

    private static T? First<T>(IEnumerable<OpenXmlElement?> sources) where T : OpenXmlElement =>
        sources.Select(s => s?.GetFirstChild<T>()).FirstOrDefault(p => p != null);

    private static bool IsOn<T>(IEnumerable<OpenXmlElement?> sources) where T : OnOffType =>
        First<T>(sources) is { } property && (property.Val == null || property.Val.Value);

    private static HighlightColor HighlightOf(IEnumerable<OpenXmlElement?> sources)
    {
        if (First<Highlight>(sources)?.Val is { } value)
        {
            string name = value.InnerText?.ToLowerInvariant() ?? "";
            if (name.Contains("yellow")) return HighlightColor.Yellow;
            if (name.Contains("green")) return HighlightColor.Green;
            if (name.Contains("blue") || name.Contains("cyan")) return HighlightColor.Blue;
            if (name.Contains("red") || name.Contains("magenta")) return HighlightColor.Pink;
            return HighlightColor.None;
        }
        // Google Docs exports highlights as shading.
        string? fill = First<Shading>(sources)?.Fill?.Value;
        return fill is { Length: 6 } && fill.All(Uri.IsHexDigit) ? Rgb.Parse(fill).NearestHighlight() : HighlightColor.None;
    }

    private int? HeadingLevel(Paragraph paragraph)
    {
        foreach (var style in StyleChain(paragraph.ParagraphProperties?.ParagraphStyleId?.Val?.Value))
        {
            string name = NameOf(style);
            if (name == "title") return 1;
            if (name.StartsWith("heading ") && int.TryParse(name[8..], out int level)) return level;
            if (style.StyleParagraphProperties?.OutlineLevel?.Val?.Value is { } styled and < 9) return styled + 1;
        }
        return paragraph.ParagraphProperties?.OutlineLevel?.Val?.Value is { } direct and < 9 ? direct + 1 : null;
    }

    private (int NumId, int Level, bool Ordered)? ListInfo(Paragraph paragraph)
    {
        var properties = paragraph.ParagraphProperties;
        var candidates = new List<NumberingProperties?> { properties?.NumberingProperties };
        candidates.AddRange(StyleChain(properties?.ParagraphStyleId?.Val?.Value).Select(s => s.StyleParagraphProperties?.NumberingProperties));
        int? numId = candidates.Select(c => c?.NumberingId?.Val?.Value).FirstOrDefault(v => v != null);
        if (numId is null or 0) return null;
        int level = candidates.Select(c => c?.NumberingLevelReference?.Val?.Value).FirstOrDefault(v => v != null) ?? 0;
        var format = LevelOf(numId.Value, level)?.NumberingFormat?.Val?.Value;
        if (format == NumberFormatValues.None) return null;
        return (numId.Value, level, format != null && format != NumberFormatValues.Bullet);
    }

    private NumberingInstance? Instance(int numId) =>
        _numbering?.Elements<NumberingInstance>().FirstOrDefault(n => n.NumberID?.Value == numId);

    private Level? LevelOf(int numId, int level)
    {
        int? abstractId = Instance(numId)?.AbstractNumId?.Val?.Value;
        return _numbering?.Elements<AbstractNum>().FirstOrDefault(a => a.AbstractNumberId?.Value == abstractId)?
            .Elements<Level>().FirstOrDefault(l => l.LevelIndex?.Value == level);
    }

    private int NextNumber(int numId, int level)
    {
        foreach (var key in _counters.Keys.Where(k => k.Num == numId && k.Level > level).ToList()) _counters.Remove(key);
        int start = Instance(numId)?.Elements<LevelOverride>().FirstOrDefault(o => o.LevelIndex?.Value == level)?
            .StartOverrideNumberingValue?.Val?.Value ?? LevelOf(numId, level)?.StartNumberingValue?.Val?.Value ?? 1;
        int number = _counters.TryGetValue((numId, level), out int current) ? current + 1 : start;
        _counters[(numId, level)] = number;
        return number;
    }
}
