using System.Text;

namespace SermonPrompter.Core;

public enum BlockKind { Paragraph, Heading, ListItem, Quote }

public enum HighlightColor { None, Yellow, Green, Pink, Blue }

public readonly record struct TextFormat(bool Bold = false, bool Italic = false, bool Underline = false,
    HighlightColor Highlight = HighlightColor.None);

/// <summary>A stretch of text with one format. "\n" is a line break within the block.</summary>
public sealed record TextRun(string Text, TextFormat Format = default);

public sealed class Block
{
    public BlockKind Kind { get; set; }
    /// <summary>Heading level (1-3) or list nesting depth (from 0).</summary>
    public int Level { get; set; }
    public bool Ordered { get; set; }
    public int Number { get; set; }
    public List<TextRun> Runs { get; set; } = [];

    public string Text => string.Concat(Runs.Select(r => r.Text));
    public int WordCount => SlideTag.Standalone(this) != null ? 0
        : Text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length;
}

public sealed class SermonDocument
{
    public List<Block> Blocks { get; } = [];

    /// <summary>Tidies whitespace, merges matching runs, drops blank blocks and makes list nesting consistent.</summary>
    public SermonDocument Normalize()
    {
        foreach (var block in Blocks)
        {
            bool heading = block.Kind == BlockKind.Heading;
            if (heading) block.Level = Math.Clamp(block.Level, 1, 3);
            block.Runs = NormalizeRuns(block.Runs, heading);
        }
        Blocks.RemoveAll(b => b.Runs.Count == 0);

        int previous = -1;
        foreach (var block in Blocks)
        {
            if (block.Kind == BlockKind.ListItem)
            {
                block.Level = Math.Clamp(block.Level, 0, previous + 1);
                previous = block.Level;
            }
            else previous = -1;
        }
        return this;
    }

    private static List<TextRun> NormalizeRuns(IEnumerable<TextRun> runs, bool heading)
    {
        var chars = new List<(char C, TextFormat F)>();
        foreach (var run in runs)
        {
            var format = heading ? run.Format with { Bold = false } : run.Format;
            foreach (char raw in run.Text.Replace("\r\n", "\n"))
            {
                char c = raw switch { '\r' or '\v' or '\u2028' or '\u2029' => '\n', '\t' => ' ', _ => raw };
                if (heading && c == '\n') c = ' ';
                if (c != '\n' && char.IsControl(c)) continue;
                if (c == '\n')
                    while (chars.Count > 0 && chars[^1].C != '\n' && char.IsWhiteSpace(chars[^1].C)) chars.RemoveAt(chars.Count - 1);
                else if (char.IsWhiteSpace(c) && (chars.Count == 0 || chars[^1].C == '\n')) continue;
                if (c == '\n' && (chars.Count == 0 || chars[^1].C == '\n')) continue;
                chars.Add((c, c == '\n' ? default : format)); // formatting on a line break is invisible
            }
        }
        while (chars.Count > 0 && char.IsWhiteSpace(chars[^1].C)) chars.RemoveAt(chars.Count - 1);

        var result = new List<TextRun>();
        var text = new StringBuilder();
        for (int i = 0; i < chars.Count; i++)
        {
            text.Append(chars[i].C);
            if (i + 1 == chars.Count || chars[i + 1].F != chars[i].F)
            {
                result.Add(new TextRun(text.ToString(), chars[i].F));
                text.Clear();
            }
        }
        return result;
    }
}
