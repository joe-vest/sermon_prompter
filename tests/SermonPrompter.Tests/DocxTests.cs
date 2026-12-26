using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using SermonPrompter.Core;

namespace SermonPrompter.Tests;

public class DocxTests
{
    private const string Ns = "xmlns:w=\"http://schemas.openxmlformats.org/wordprocessingml/2006/main\"";

    private const string Styles = """
        <w:style w:type="paragraph" w:default="1" w:styleId="Normal"><w:name w:val="Normal"/></w:style>
        <w:style w:type="paragraph" w:styleId="H1"><w:name w:val="heading 1"/><w:basedOn w:val="Normal"/><w:rPr><w:b/></w:rPr></w:style>
        <w:style w:type="paragraph" w:styleId="Loud"><w:name w:val="Loud"/><w:basedOn w:val="Normal"/><w:rPr><w:b/></w:rPr></w:style>
        <w:style w:type="paragraph" w:styleId="Louder"><w:name w:val="Louder"/><w:basedOn w:val="Loud"/></w:style>
        <w:style w:type="paragraph" w:styleId="Q"><w:name w:val="Intense Quote"/><w:rPr><w:i/></w:rPr></w:style>
        <w:style w:type="character" w:styleId="Emph"><w:name w:val="Emphasis"/><w:rPr><w:i/></w:rPr></w:style>
        """;

    private const string Numbering = """
        <w:abstractNum w:abstractNumId="0"><w:lvl w:ilvl="0"><w:start w:val="1"/><w:numFmt w:val="decimal"/></w:lvl>
          <w:lvl w:ilvl="1"><w:start w:val="1"/><w:numFmt w:val="bullet"/></w:lvl></w:abstractNum>
        <w:num w:numId="1"><w:abstractNumId w:val="0"/></w:num>
        """;

    private static (SermonDocument Doc, IReadOnlyList<string> Notes) Import(string body)
    {
        var stream = new MemoryStream();
        using (var package = WordprocessingDocument.Create(stream, WordprocessingDocumentType.Document))
        {
            var main = package.AddMainDocumentPart();
            main.Document = new Document($"<w:document {Ns}><w:body>{body}</w:body></w:document>");
            main.AddNewPart<StyleDefinitionsPart>().Styles = new Styles($"<w:styles {Ns}>{Styles}</w:styles>");
            main.AddNewPart<NumberingDefinitionsPart>().Numbering = new Numbering($"<w:numbering {Ns}>{Numbering}</w:numbering>");
        }
        stream.Position = 0;
        return DocxImporter.Import(stream);
    }

    private static string R(string text, string props = "") => $"<w:r><w:rPr>{props}</w:rPr><w:t xml:space=\"preserve\">{text}</w:t></w:r>";
    private static string P(string content, string props = "") => $"<w:p><w:pPr>{props}</w:pPr>{content}</w:p>";
    private static string Style(string id) => $"<w:pStyle w:val=\"{id}\"/>";

    [Fact]
    public void KeepsDirectAndStyledFormatting()
    {
        var doc = Import(
            P(R("Title"), Style("H1")) +
            P(R("loud") + R("quiet", "<w:b w:val=\"0\"/>"), Style("Louder")) +
            P(R("a", "<w:rStyle w:val=\"Emph\"/>") + R("b", "<w:u w:val=\"single\"/>") + R("c", "<w:u w:val=\"none\"/>") +
              R("d", "<w:highlight w:val=\"cyan\"/>") + R("e", "<w:shd w:val=\"clear\" w:fill=\"FFFF00\"/>") + R("gone", "<w:vanish/>")) +
            P(R("Blessed"), Style("Q"))).Doc;

        Assert.Equal(BlockKind.Heading, doc.Blocks[0].Kind);
        Assert.Equal([new("loud", new(Bold: true)), new("quiet")], doc.Blocks[1].Runs);
        Assert.Equal([new("a", new(Italic: true)), new("b", new(Underline: true)), new("c"),
            new("d", new(Highlight: HighlightColor.Blue)), new("e", new(Highlight: HighlightColor.Yellow))], doc.Blocks[2].Runs);
        Assert.Equal(BlockKind.Quote, doc.Blocks[3].Kind);
    }

    [Fact]
    public void NumbersLists()
    {
        string Item(string text, int level) => P(R(text), $"<w:numPr><w:ilvl w:val=\"{level}\"/><w:numId w:val=\"1\"/></w:numPr>");
        var doc = Import(Item("one", 0) + Item("sub", 1) + P(R("between")) + Item("two", 0)).Doc;
        Assert.Equal((1, true, 0), (doc.Blocks[0].Number, doc.Blocks[0].Ordered, doc.Blocks[0].Level));
        Assert.Equal((false, 1), (doc.Blocks[1].Ordered, doc.Blocks[1].Level));
        Assert.Equal(2, doc.Blocks[3].Number);
    }

    [Fact]
    public void AcceptsTrackedChanges()
    {
        const string who = "w:id=\"1\" w:author=\"x\"";
        var doc = Import(
            P(R("Keep ") + $"<w:del {who}><w:r><w:delText>old</w:delText></w:r></w:del><w:ins {who}>{R("new")}</w:ins>") +
            P(R("Joined "), $"<w:rPr><w:del {who}/></w:rPr>") + P(R("together"))).Doc;
        Assert.Equal(["Keep new", "Joined together"], doc.Blocks.Select(b => b.Text));
    }

    [Fact]
    public void KeepsTableTextLinksAndLineBreaks()
    {
        var (doc, notes) = Import(
            $"<w:tbl><w:tr><w:tc>{P(R("A"))}</w:tc><w:tc>{P(R("B"))}</w:tc></w:tr></w:tbl>" +
            $"<w:sdt><w:sdtContent>{P(R("in control"))}</w:sdtContent></w:sdt>" +
            P($"<w:hyperlink>{R("link")}</w:hyperlink><w:r><w:br/><w:t>next</w:t></w:r>") + P(R("[Slide 4]")));
        Assert.Equal(["A | B", "in control", "link\nnext", "[Slide 4]"], doc.Blocks.Select(b => b.Text));
        Assert.Contains(notes, n => n.Contains("table"));
        Assert.Equal("4", SlideTag.Standalone(doc.Blocks[3]));
    }
}
