using SermonPrompter.Core;

namespace SermonPrompter.Tests;

internal static class Samples
{
    public static Block Para(params TextRun[] runs) => new() { Runs = [.. runs] };
    public static Block Para(string text) => Para(new TextRun(text));

    /// <summary>A comparable description of a document, treating bold/italic on spaces as irrelevant.</summary>
    public static string Describe(SermonDocument document) => string.Join("\n---\n", document.Blocks.Select(b =>
        $"{b.Kind} {b.Level} {b.Ordered} {b.Number}: " + string.Concat(b.Runs.SelectMany(r => r.Text.Select(c =>
        {
            var f = char.IsWhiteSpace(c) ? r.Format with { Bold = false, Italic = false } : r.Format;
            return $"{c}{(f.Bold ? "b" : "")}{(f.Italic ? "i" : "")}{(f.Underline ? "u" : "")}{(int)f.Highlight}";
        })))));

    public static SermonDocument Random(int seed)
    {
        var random = new Random(seed);
        string[] pieces = ["Grace", "and", " ", " ", " peace ", "\n", "**", "*", "_", "==", "=", "#", "1. ", "- ", "+ ", "> ", "`", "<u>",
            "</b>", "&amp;", "\"Amen!\"", "(", ")", "[SLIDE: John 3:16]", "[slide]", "[", "]", ":", "\\", "~~~", "|", "—", "é", ".", ",", "!", "http://a.b"];
        var document = new SermonDocument();
        for (int i = random.Next(1, 8); i > 0; i--)
        {
            var block = new Block { Kind = (BlockKind)random.Next(4), Level = random.Next(0, 4), Ordered = random.Next(2) == 0 };
            if (block.Kind != BlockKind.ListItem) block.Ordered = false;
            if (block.Kind is BlockKind.Paragraph or BlockKind.Quote) block.Level = 0;
            block.Number = block.Ordered ? random.Next(1, 30) : 0;
            for (int r = random.Next(1, 6); r > 0; r--)
                block.Runs.Add(new TextRun(string.Concat(Enumerable.Range(0, random.Next(1, 6)).Select(_ => pieces[random.Next(pieces.Length)])),
                    random.Next(2) == 0 ? default : new TextFormat(random.Next(2) == 0, random.Next(2) == 0, random.Next(4) == 0,
                        random.Next(3) == 0 ? (HighlightColor)random.Next(5) : 0)));
            document.Blocks.Add(block);
        }
        return document.Normalize();
    }
}
