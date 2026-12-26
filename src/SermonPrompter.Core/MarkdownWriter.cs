using System.Text;
using System.Text.RegularExpressions;

namespace SermonPrompter.Core;

public static partial class MarkdownWriter
{
    public static string Write(SermonDocument document)
    {
        document.Normalize();
        var output = new StringBuilder();
        Block? previous = null;
        foreach (var block in document.Blocks)
        {
            if (previous != null)
                output.Append(JoinsList(previous, block) ? "\n" : "\n\n");
            output.Append(WriteBlock(block));
            previous = block;
        }
        return output.Length == 0 ? "" : output.Append('\n').ToString();
    }

    // A new numbered list that doesn't start at 1 is only recognised after a blank line.
    private static bool JoinsList(Block previous, Block block) =>
        previous.Kind == BlockKind.ListItem && block.Kind == BlockKind.ListItem
        && (!block.Ordered || block.Number == 1 || block.Level < previous.Level
            || (block.Level == previous.Level && previous.Ordered));

    private static string WriteBlock(Block block)
    {
        // Prefer readable markdown. Where its rules can't express the formatting exactly
        // (for example bold ending mid-word after punctuation), use HTML tags instead.
        string pretty = Compose(block, html: false);
        return Survives(block, pretty) ? pretty : Compose(block, html: true);
    }

    private static bool Survives(Block block, string markdown)
    {
        var parsed = MarkdownReader.Read(markdown).Blocks;
        return parsed.Count == 1 && Signature(parsed[0]).SequenceEqual(Signature(block));
    }

    // Bold and italic are invisible on whitespace, so differences there don't matter.
    private static IEnumerable<(char, TextFormat)> Signature(Block block) =>
        block.Runs.SelectMany(r => r.Text.Select(c =>
            (c, char.IsWhiteSpace(c) ? r.Format with { Bold = false, Italic = false } : r.Format)));

    private static string Compose(Block block, bool html)
    {
        var text = new StringBuilder();
        foreach (var run in block.Runs) text.Append(WriteRun(run, block.Kind == BlockKind.Heading, html));

        var lines = text.ToString().Split('\n').Select(EscapeLineStart).ToArray();
        string indent = block.Kind == BlockKind.ListItem ? new string(' ', block.Level * 4) : "";
        string prefix = block.Kind switch
        {
            BlockKind.Heading => new string('#', block.Level) + " ",
            BlockKind.ListItem => indent + (block.Ordered ? $"{Math.Max(0, block.Number)}. " : "- "),
            BlockKind.Quote => "> ",
            _ => "",
        };
        string next = block.Kind == BlockKind.Quote ? "> " : new string(' ', block.Kind == BlockKind.ListItem ? prefix.Length : 0);
        return prefix + string.Join("\\\n" + next, lines);
    }

    private static string WriteRun(TextRun run, bool heading, bool html)
    {
        var f = run.Format;
        string text = Escape(run.Text, heading);
        if (html)
        {
            if (f.Italic) text = $"<i>{text}</i>";
            if (f.Bold) text = $"<b>{text}</b>";
        }
        else if (f.Bold || f.Italic)
        {
            string marks = (f.Bold ? "**" : "") + (f.Italic ? "*" : "");
            text = WrapTrimmed(text, marks);
        }
        if (f.Highlight == HighlightColor.Yellow && !html) text = WrapTrimmed(text, "==");
        else if (f.Highlight == HighlightColor.Yellow) text = $"<mark>{text}</mark>";
        else if (f.Highlight != HighlightColor.None)
            text = $"<mark class=\"{f.Highlight.ToString().ToLowerInvariant()}\">{text}</mark>";
        if (f.Underline) text = $"<u>{text}</u>";
        return text;
    }

    private static string WrapTrimmed(string text, string marks)
    {
        string core = text.Trim();
        if (core.Length == 0) return text;
        int start = text.IndexOf(core, StringComparison.Ordinal);
        return text[..start] + marks + core + marks + text[(start + core.Length)..];
    }

    private static string Escape(string text, bool heading)
    {
        var output = new StringBuilder();
        int position = 0;
        foreach (Match tag in SlideTag.Pattern().Matches(text))
        {
            EscapeInto(output, text[position..tag.Index], heading);
            output.Append('[');
            EscapeInto(output, tag.Value[1..^1], heading);
            output.Append(']');
            position = tag.Index + tag.Length;
            // "](", "][" and "]:" would turn the tag into a link.
            if (position < text.Length && text[position] is '(' or ':') output.Append('\\');
        }
        EscapeInto(output, text[position..], heading);
        return output.ToString();
    }

    private static void EscapeInto(StringBuilder output, string text, bool heading)
    {
        foreach (char c in text)
        {
            if (c is '\\' or '`' or '*' or '_' or '[' or ']' or '<' or '&' or '~' or '=' || (heading && c == '#'))
                output.Append('\\');
            output.Append(c);
        }
    }

    private static string EscapeLineStart(string line)
    {
        if (line.Length == 0) return line;
        if (line[0] is '#' or '>' or '-' or '+') return "\\" + line;
        var number = LeadingNumber().Match(line);
        return number.Success ? line.Insert(number.Groups[1].Length, "\\") : line;
    }

    [GeneratedRegex(@"^(\d{1,9})[.)]")]
    private static partial Regex LeadingNumber();
}
