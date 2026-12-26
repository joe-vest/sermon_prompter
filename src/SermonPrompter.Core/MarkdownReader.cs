using Markdig;
using Markdig.Extensions.EmphasisExtras;
using Markdig.Parsers;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;
using System.Text.RegularExpressions;

namespace SermonPrompter.Core;

public static partial class MarkdownReader
{
    private static readonly MarkdownPipeline Pipeline = Build();

    private static MarkdownPipeline Build()
    {
        var builder = new MarkdownPipelineBuilder().UseEmphasisExtras(EmphasisExtraOptions.Marked);
        // Without this, a line starting with a tag could be swallowed as raw HTML.
        builder.BlockParsers.TryRemove<HtmlBlockParser>();
        return builder.Build();
    }

    public static SermonDocument Read(string markdown)
    {
        var document = new SermonDocument();
        foreach (var block in Markdown.Parse(markdown, Pipeline)) Add(document, block, 0, false);
        return document.Normalize();
    }

    /// <summary>Plain text: each non-blank line is a paragraph.</summary>
    public static SermonDocument ReadPlainText(string text)
    {
        var document = new SermonDocument();
        foreach (var line in text.ReplaceLineEndings("\n").Split('\n'))
            document.Blocks.Add(new Core.Block { Runs = [new TextRun(line)] });
        return document.Normalize();
    }

    private static void Add(SermonDocument document, Markdig.Syntax.Block source, int depth, bool quote)
    {
        switch (source)
        {
            case LinkReferenceDefinitionGroup:
                break;
            case HeadingBlock heading:
                document.Blocks.Add(new Core.Block { Kind = BlockKind.Heading, Level = heading.Level, Runs = Runs(heading.Inline) });
                break;
            case ParagraphBlock paragraph:
                document.Blocks.Add(new Core.Block
                {
                    Kind = quote ? BlockKind.Quote : BlockKind.Paragraph,
                    Runs = Runs(paragraph.Inline),
                });
                break;
            case ListBlock list:
                foreach (var item in list.OfType<ListItemBlock>())
                {
                    bool first = true;
                    foreach (var child in item)
                    {
                        if (first && child is ParagraphBlock text)
                            document.Blocks.Add(new Core.Block
                            {
                                Kind = BlockKind.ListItem,
                                Level = depth,
                                Ordered = list.IsOrdered,
                                Number = list.IsOrdered ? item.Order : 0,
                                Runs = Runs(text.Inline),
                            });
                        else Add(document, child, depth + 1, quote);
                        first = false;
                    }
                }
                break;
            case QuoteBlock quoted:
                foreach (var child in quoted) Add(document, child, depth, true);
                break;
            case ContainerBlock container:
                foreach (var child in container) Add(document, child, depth, quote);
                break;
            case LeafBlock leaf and not ThematicBreakBlock:
                document.Blocks.Add(new Core.Block { Runs = [new TextRun(leaf.Lines.ToString())] });
                break;
        }
    }

    private sealed class HtmlState
    {
        public int Bold, Italic, Underline;
        public HighlightColor Mark;
    }

    private static List<TextRun> Runs(ContainerInline? container)
    {
        var runs = new List<TextRun>();
        if (container != null) Walk(container, default, new HtmlState(), runs);
        return runs;
    }

    private static void Walk(ContainerInline container, TextFormat format, HtmlState html, List<TextRun> runs)
    {
        void Emit(string text) => runs.Add(new TextRun(text, new TextFormat(
            format.Bold || html.Bold > 0, format.Italic || html.Italic > 0, format.Underline || html.Underline > 0,
            html.Mark != HighlightColor.None ? html.Mark : format.Highlight)));

        foreach (var inline in container)
        {
            switch (inline)
            {
                case LiteralInline literal: Emit(literal.Content.ToString()); break;
                case CodeInline code: Emit(code.Content); break;
                case HtmlEntityInline entity: Emit(entity.Transcoded.ToString()); break;
                case AutolinkInline link: Emit(link.Url); break;
                case LineBreakInline lineBreak: Emit(lineBreak.IsHard ? "\n" : " "); break;
                case HtmlInline tag: Apply(tag.Tag, html); break;
                case EmphasisInline emphasis:
                    Walk(emphasis, emphasis.DelimiterChar == '=' ? format with { Highlight = HighlightColor.Yellow }
                        : emphasis.DelimiterCount >= 2 ? format with { Bold = true }
                        : format with { Italic = true }, html, runs);
                    break;
                case DelimiterInline delimiter:
                    Emit(delimiter.ToLiteral());
                    Walk(delimiter, format, html, runs);
                    break;
                case ContainerInline child: Walk(child, format, html, runs); break;
            }
        }
    }

    private static void Apply(string tag, HtmlState html)
    {
        var match = TagPattern().Match(tag);
        if (!match.Success) return;
        int step = match.Groups[1].Length > 0 ? -1 : 1;
        switch (match.Groups[2].Value.ToLowerInvariant())
        {
            case "b" or "strong": html.Bold = Math.Max(0, html.Bold + step); break;
            case "i" or "em": html.Italic = Math.Max(0, html.Italic + step); break;
            case "u" or "ins": html.Underline = Math.Max(0, html.Underline + step); break;
            case "mark":
                html.Mark = step < 0 ? HighlightColor.None
                    : Enum.GetValues<HighlightColor>().FirstOrDefault(
                        c => c != HighlightColor.None && tag.Contains(c.ToString(), StringComparison.OrdinalIgnoreCase),
                        HighlightColor.Yellow);
                break;
        }
    }

    [GeneratedRegex(@"^<\s*(/?)\s*([a-zA-Z]+)")]
    private static partial Regex TagPattern();
}
