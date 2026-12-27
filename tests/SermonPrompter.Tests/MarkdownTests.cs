using SermonPrompter.Core;
using static SermonPrompter.Tests.Samples;

namespace SermonPrompter.Tests;

public class MarkdownTests
{
    [Fact]
    public void RandomDocumentsSurviveSaving()
    {
        for (int seed = 0; seed < 5000; seed++)
        {
            var original = Random(seed);
            string markdown = MarkdownWriter.Write(original);
            string expected = Describe(original), actual = Describe(MarkdownReader.Read(markdown));
            Assert.True(expected == actual, $"seed {seed}\n{markdown}\nEXPECTED\n{expected}\nACTUAL\n{actual}");
        }
    }

    [Fact]
    public void CommonFormattingIsReadable()
    {
        var doc = new SermonDocument();
        doc.Blocks.Add(new Block { Kind = BlockKind.Heading, Level = 1, Runs = [new("Grace")] });
        doc.Blocks.Add(Para(new("God is "), new("good ", new(Bold: true)), new("always", new(Highlight: HighlightColor.Yellow)), new("!")));
        doc.Blocks.Add(Para("[SLIDE: John 3:16]"));
        doc.Blocks.Add(Para(new("x", new(Underline: true)), new("y", new(Highlight: HighlightColor.Green))));
        Assert.Equal("# Grace\n\nGod is **good** ==always==!\n\n[SLIDE: John 3:16]\n\n<u>x</u><mark class=\"green\">y</mark>\n",
            MarkdownWriter.Write(doc));
    }

    [Fact]
    public void ReadsOrdinaryMarkdown()
    {
        var doc = MarkdownReader.Read("Title\n=====\n\nOne\nline with *it* and __bold__ and [a link](http://x.y).\n\n3. three\n4. four\n   - nested\n\n***\n\n> quoted");
        Assert.Equal([BlockKind.Heading, BlockKind.Paragraph, BlockKind.ListItem, BlockKind.ListItem, BlockKind.ListItem, BlockKind.Quote],
            doc.Blocks.Select(b => b.Kind));
        Assert.Equal("One line with it and bold and a link.", doc.Blocks[1].Text);
        Assert.Equal(4, doc.Blocks[3].Number);
        Assert.Equal(1, doc.Blocks[4].Level);
    }

    [Theory]
    [InlineData("[SLIDE]", "")]
    [InlineData("[slide 4]", "4")]
    [InlineData(" [Slide: John 3:16] ", "John 3:16")]
    [InlineData("[SLIDE - The Cross]", "The Cross")]
    [InlineData("[slideshow]", null)]
    [InlineData("SLIDE 4", null)]
    [InlineData("Look here [SLIDE 4]", null)]
    [InlineData("[SLIDE 1] [SLIDE 2]", null)]
    public void RecognisesSlideTags(string text, string? label) => Assert.Equal(label, SlideTag.Standalone(text));

    [Theory]
    [InlineData("", "[SLIDE: ]")]
    [InlineData("  John\r\n3:16 ", "[SLIDE: John 3:16]")]
    [InlineData("the [real] cross", "[SLIDE: the real cross]")]
    [InlineData("1.\tone\r\n2.\ttwo", "[SLIDE: one two]")]
    public void CreatesTagsFromSelectedText(string text, string tag) => Assert.Equal(tag, SlideTag.Create(text));

    [Fact]
    public void FindsInlineSlideTags() => Assert.Equal(2, SlideTag.Pattern().Count("Turn [SLIDE 1] and then [Slide: x] on"));
}
