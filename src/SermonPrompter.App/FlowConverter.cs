using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;
using SermonPrompter.Core;
using Block = SermonPrompter.Core.Block;

namespace SermonPrompter.App;

/// <summary>Converts between the sermon model and the document shown in the editor.</summary>
public static class FlowConverter
{
    // Unusual sizes, so ordinary large text pasted from elsewhere isn't mistaken for a heading.
    private static readonly double[] HeadingSizes = [30.3, 25.3, 21.3];
    public const double BodySize = 18;

    private static readonly Dictionary<HighlightColor, SolidColorBrush> Highlights = new()
    {
        [HighlightColor.Yellow] = Rgb.Parse("#FFF176").Brush(),
        [HighlightColor.Green] = Rgb.Parse("#A5E8B0").Brush(),
        [HighlightColor.Pink] = Rgb.Parse("#F8B4CC").Brush(),
        [HighlightColor.Blue] = Rgb.Parse("#A9D8F5").Brush(),
    };

    public static Brush? HighlightBrush(HighlightColor color) => Highlights.GetValueOrDefault(color);

    public static FlowDocument ToFlow(SermonDocument document)
    {
        var flow = new FlowDocument { FontFamily = new FontFamily("Segoe UI"), FontSize = BodySize };
        for (int i = 0; i < document.Blocks.Count;)
        {
            var block = document.Blocks[i];
            if (block.Kind == BlockKind.ListItem) flow.Blocks.Add(BuildList(document.Blocks, ref i, block.Level));
            else
            {
                flow.Blocks.Add(ToParagraph(block));
                i++;
            }
        }
        if (flow.Blocks.Count == 0) flow.Blocks.Add(new Paragraph());
        return flow;
    }

    private static List BuildList(List<Block> blocks, ref int i, int level)
    {
        var first = blocks[i];
        var list = new List
        {
            MarkerStyle = first.Ordered ? TextMarkerStyle.Decimal : TextMarkerStyle.Disc,
            StartIndex = Math.Max(1, first.Number),
        };
        int number = first.Number;
        ListItem? item = null;
        while (i < blocks.Count && blocks[i].Kind == BlockKind.ListItem)
        {
            var block = blocks[i];
            if (block.Level > level && item != null) item.Blocks.Add(BuildList(blocks, ref i, block.Level));
            else if (block.Level < level || block.Ordered != first.Ordered || (block.Ordered && block.Number != number)) break;
            else
            {
                list.ListItems.Add(item = new ListItem(ToParagraph(block)));
                number++;
                i++;
            }
        }
        return list;
    }

    private static Paragraph ToParagraph(Block block)
    {
        var paragraph = new Paragraph();
        Style(paragraph, block.Kind, block.Level);
        foreach (var run in block.Runs)
        {
            string[] lines = run.Text.Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                if (i > 0) paragraph.Inlines.Add(new LineBreak());
                if (lines[i].Length == 0) continue;
                var inline = new Run(lines[i]);
                if (run.Format.Bold) inline.FontWeight = FontWeights.Bold;
                if (run.Format.Italic) inline.FontStyle = FontStyles.Italic;
                if (run.Format.Underline) inline.TextDecorations = TextDecorations.Underline;
                if (HighlightBrush(run.Format.Highlight) is { } brush) inline.Background = brush;
                paragraph.Inlines.Add(inline);
            }
        }
        return paragraph;
    }

    public static void Style(Paragraph paragraph, BlockKind kind, int level = 0)
    {
        paragraph.ClearValue(TextElement.FontSizeProperty);
        paragraph.ClearValue(TextElement.FontWeightProperty);
        paragraph.ClearValue(System.Windows.Documents.Block.BorderThicknessProperty);
        paragraph.ClearValue(System.Windows.Documents.Block.BorderBrushProperty);
        paragraph.ClearValue(System.Windows.Documents.Block.PaddingProperty);
        if (kind == BlockKind.Heading)
        {
            paragraph.FontSize = HeadingSizes[Math.Clamp(level, 1, 3) - 1];
            paragraph.FontWeight = FontWeights.Bold;
        }
        else if (kind == BlockKind.Quote)
        {
            paragraph.BorderThickness = new Thickness(4, 0, 0, 0);
            paragraph.BorderBrush = Brushes.DarkGray;
            paragraph.Padding = new Thickness(14, 0, 0, 0);
        }
    }

    public static (BlockKind Kind, int Level) KindOf(Paragraph paragraph)
    {
        if (paragraph.ReadLocalValue(TextElement.FontSizeProperty) is double size)
        {
            int index = Array.FindIndex(HeadingSizes, s => Math.Abs(s - size) < 0.05);
            if (index >= 0) return (BlockKind.Heading, index + 1);
        }
        return paragraph.BorderThickness is { Left: > 0, Top: 0 } ? (BlockKind.Quote, 0) : (BlockKind.Paragraph, 0);
    }

    public static SermonDocument FromFlow(FlowDocument flow)
    {
        var document = new SermonDocument();
        AddBlocks(document, flow.Blocks, 0);
        return document.Normalize();
    }

    private static void AddBlocks(SermonDocument document, BlockCollection blocks, int depth)
    {
        foreach (var block in blocks)
        {
            switch (block)
            {
                case Paragraph paragraph:
                    var (kind, level) = KindOf(paragraph);
                    document.Blocks.Add(new Block { Kind = kind, Level = level, Runs = Runs(paragraph) });
                    break;
                case Section section: AddBlocks(document, section.Blocks, depth); break;
                case List list: AddList(document, list, depth); break;
                case Table table:
                    foreach (var cell in table.RowGroups.SelectMany(g => g.Rows).SelectMany(r => r.Cells))
                        AddBlocks(document, cell.Blocks, depth);
                    break;
            }
        }
    }

    private static void AddList(SermonDocument document, List list, int depth)
    {
        bool ordered = list.MarkerStyle >= TextMarkerStyle.LowerRoman;
        int number = list.StartIndex;
        foreach (var item in list.ListItems)
        {
            bool first = true;
            foreach (var block in item.Blocks.ToList())
            {
                if (first && block is Paragraph paragraph)
                {
                    var runs = Runs(paragraph);
                    if (runs.Any(r => !string.IsNullOrWhiteSpace(r.Text)))
                        document.Blocks.Add(new Block
                        {
                            Kind = BlockKind.ListItem,
                            Level = depth,
                            Ordered = ordered,
                            Number = ordered ? number++ : 0,
                            Runs = runs,
                        });
                }
                else if (block is List nested) AddList(document, nested, depth + 1);
                else if (block is Paragraph extra) document.Blocks.Add(new Block { Runs = Runs(extra) });
                first = false;
            }
        }
    }

    private static List<TextRun> Runs(Paragraph paragraph)
    {
        var runs = new List<TextRun>();
        Collect(paragraph.Inlines, runs, false, HighlightColor.None);
        return runs;
    }

    private static void Collect(InlineCollection inlines, List<TextRun> runs, bool underline, HighlightColor highlight)
    {
        foreach (var inline in inlines)
        {
            bool u = underline || inline.TextDecorations?.Any(d => d.Location == TextDecorationLocation.Underline) == true;
            var h = inline.Background is SolidColorBrush { Color: { A: > 0 } c } ? new Rgb(c.R, c.G, c.B).NearestHighlight() : highlight;
            var format = new TextFormat(inline.FontWeight.ToOpenTypeWeight() >= 600,
                inline.FontStyle != FontStyles.Normal, u, h);
            switch (inline)
            {
                case Run run: runs.Add(new TextRun(run.Text, format)); break;
                case LineBreak: runs.Add(new TextRun("\n", format)); break;
                case Span span: Collect(span.Inlines, runs, u, h); break;
            }
        }
    }

    public static IEnumerable<Paragraph> Paragraphs(BlockCollection blocks)
    {
        foreach (var block in blocks)
        {
            if (block is Paragraph paragraph) yield return paragraph;
            else if (block is Section section) foreach (var p in Paragraphs(section.Blocks)) yield return p;
            else if (block is List list)
                foreach (var item in list.ListItems)
                    foreach (var p in Paragraphs(item.Blocks)) yield return p;
        }
    }
}
