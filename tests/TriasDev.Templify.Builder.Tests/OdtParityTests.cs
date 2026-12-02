// Copyright (c) 2026 TriasDev GmbH & Co. KG
// Licensed under the MIT License. See LICENSE file in the project root for full license information.

using System.Xml.Linq;
using TriasDev.Templify.Core;
using TriasDev.Templify.Tests.Helpers;

namespace TriasDev.Templify.Builder.Tests;

/// <summary>#298: ODT lays out like DOCX in LibreOffice — inherited spacing (F10), space after a page break (F11).</summary>
public sealed class OdtParityTests
{
    private static readonly XNamespace _style = "urn:oasis:names:tc:opendocument:xmlns:style:1.0";
    private static readonly XNamespace _fo = "urn:oasis:names:tc:opendocument:xmlns:xsl-fo-compatible:1.0";
    private static readonly XNamespace _text = "urn:oasis:names:tc:opendocument:xmlns:text:1.0";
    private static readonly XNamespace _office = "urn:oasis:names:tc:opendocument:xmlns:office:1.0";

    private static readonly ParagraphStyleKey _body = new ParagraphStyleKey("Body", "Body Copy");
    private static readonly ParagraphStyleKey _label = new ParagraphStyleKey("Label", "Label Line");
    private static readonly ParagraphStyleKey _note = new ParagraphStyleKey("Note", "Note Line");
    private static readonly ParagraphStyleKey _heading = new ParagraphStyleKey("Head", "Head Line");

    public static TheoryData<TemplateFormat> Formats => new TheoryData<TemplateFormat>(BuilderHarness.Formats);

    private static TestDefinition Define(Action<TemplateComposer, BlockComposer> content) => new TestDefinition(t =>
    {
        t.Styles(StyleSheet.Create(s =>
        {
            s.Paragraph(_body, p => p.Size(10.Pt()).SpaceBefore(4.Pt()).SpaceAfter(10.Pt()));
            s.Paragraph(_label, p => p.BasedOn(_body).SpaceBefore(2.Pt()));
            s.Paragraph(_note, p => p.Size(9.Pt()).SpaceAfter(3.Pt()));
            s.Paragraph(_heading, p => p.BasedOn(_body).Size(16.Pt()).SpaceBefore(28.Pt()));
        }));
        t.Content(c => content(t, c));
    });

    [Fact]
    public void DerivedStyle_SettingOneSpacing_RestatesTheOther()
    {
        XDocument styles = BuilderHarness.ReadXml(BuilderHarness.Build(Define((_, c) => c.Paragraph(_label, "x")), TemplateFormat.Odt).Content.ToArray(), "styles.xml");
        XElement label = Properties(styles, "Label");
        Assert.Equal(("2pt", "10pt"), (label.Attribute(_fo + "margin-top")!.Value, label.Attribute(_fo + "margin-bottom")!.Value));

        // A style without a parent of its own inherits zero from Standard: nothing to restate.
        Assert.Null(Properties(styles, "Note").Attribute(_fo + "margin-top"));
    }

    [Fact]
    public void ParagraphAfterPageBreak_HasNoSpaceBefore()
    {
        TestDefinition definition = Define((_, c) => c.Paragraph(_body, "Alpha").PageBreak().Paragraph(_heading, "Echo").Paragraph(_body, "Foxtrot"));
        GeneratedTemplate template = BuilderHarness.Build(definition, TemplateFormat.Odt);
        BuilderHarness.AssertInvariants(definition, template);

        XElement echo = ParagraphStyle(template, "Echo");
        Assert.Equal("Head", echo.Attribute(_style + "parent-style-name")!.Value);
        XElement properties = echo.Element(_style + "paragraph-properties")!;
        Assert.Equal(("0pt", "10pt"), (properties.Attribute(_fo + "margin-top")!.Value, properties.Attribute(_fo + "margin-bottom")!.Value));
        Assert.Equal("Body", ParagraphStyleName(template, "Foxtrot"));
    }

    [Fact]
    public void ParagraphAfterPageBreak_KeepsItsOtherOptions()
    {
        TestDefinition definition = Define((_, c) => c.PageBreak().Paragraph(_heading, "Echo", p => p.SpaceBefore(9.Pt()).KeepWithNext()));
        XElement properties = ParagraphStyle(BuilderHarness.Build(definition, TemplateFormat.Odt), "Echo").Element(_style + "paragraph-properties")!;
        Assert.Equal("0pt", properties.Attribute(_fo + "margin-top")!.Value);
        Assert.Equal("always", properties.Attribute(_fo + "keep-with-next")!.Value);
    }

    [Fact]
    public void ParagraphAfterPageBreakAndMarker_HasNoSpaceBefore()
    {
        TestDefinition definition = Define((t, c) => c.PageBreak().If(t.Data["show"], b => b.Paragraph(_heading, "Echo")));
        XElement properties = ParagraphStyle(BuilderHarness.Build(definition, TemplateFormat.Odt), "Echo").Element(_style + "paragraph-properties")!;
        Assert.Equal("0pt", properties.Attribute(_fo + "margin-top")!.Value);
    }

    [Fact]
    public void LoopAfterPageBreak_KeepsItsSpace()
    {
        // Every copy of a loop body would lose its space; LibreOffice's DOCX import zeroes only the first.
        TestDefinition definition = Define((t, c) => c.PageBreak().ForEach(t.Data["items"], "i", (i, b) => b.Paragraph(_heading, "Echo")));
        Assert.Equal("Head", ParagraphStyleName(BuilderHarness.Build(definition, TemplateFormat.Odt), "Echo"));
    }

    [Fact]
    public void PageBreakInACell_KeepsTheSpace()
    {
        // LibreOffice ignores a page break in a table cell and keeps the space in DOCX too.
        TestDefinition definition = Define((_, c) => c.Table(tb =>
        {
            tb.Columns(cols => cols.Relative(1));
            tb.Row(r => r.Cell(x => x.Paragraph(_body, "One").PageBreak().Paragraph(_heading, "Echo")));
        }));
        Assert.Equal("Head", ParagraphStyleName(BuilderHarness.Build(definition, TemplateFormat.Odt), "Echo"));
    }

    [Fact]
    public void TopOfPage_DoesNotChangeTheModel()
    {
        // The ODT writer works on copies: the DOCX and the JSON of the same definition stay as they were.
        TestDefinition definition = Define((t, c) => c.PageBreak().If(t.Data["show"], b => b.Paragraph(_heading, "Echo")).Else(b => b.Paragraph(_heading, "Golf")));
        GeneratedTemplate odt = BuilderHarness.Build(definition, TemplateFormat.Odt);
        BuilderHarness.AssertInvariants(definition, odt);
        BuilderHarness.AssertInvariants(definition, BuilderHarness.Build(definition, TemplateFormat.Docx));
    }

    public static TheoryData<string, string> TopOfPageCases => new TheoryData<string, string>
    {
        { "else", "Golf" },
        { "table", "Tango" },
        { "rule", "Romeo" },
        { "list", "Lima" },
    };

    [Theory]
    [MemberData(nameof(TopOfPageCases))]
    [Trait("Category", "LibreOffice")]
    public void LibreOffice_ContentAfterPageBreakStartsLikeDocx(string kind, string word)
    {
        ListStyleKey bullets = new ListStyleKey("Bullets");
        TestDefinition definition = new TestDefinition(t =>
        {
            t.Styles(StyleSheet.Create(s =>
            {
                s.Paragraph(_body, p => p.Size(10.Pt()).SpaceBefore(4.Pt()).SpaceAfter(10.Pt()));
                s.Paragraph(_heading, p => p.BasedOn(_body).Size(16.Pt()).SpaceBefore(28.Pt()));
                s.List(bullets, l => l.ItemStyle(_heading).Level(0, "•", 6.Mm(), 4.Mm()));
            }));
            t.Content(c =>
            {
                c.Paragraph(_body, "Alpha").PageBreak();
                switch (kind)
                {
                    case "else":
                        c.If(t.Data["show"], b => b.Paragraph(_heading, "Hotel")).Else(b => b.Paragraph(_heading, word));
                        break;
                    case "table":
                        c.Table(tb =>
                        {
                            tb.SpaceBefore(20.Pt());
                            tb.Columns(cols => cols.Relative(1));
                            tb.Row(r => r.Cell(word));
                        });
                        break;
                    case "rule":
                        c.Rule(1.Pt(), Color.FromHex("000000"), 20.Pt(), 5.Pt()).Paragraph(_body, word);
                        break;
                    default:
                        c.List(bullets, l => l.Item(word).Item("Mike"));
                        break;
                }
            });
        });
        const string data = """{ "show": false }""";
        double docx = PdfLayout.Words(PdfLayout.Pdf(definition, TemplateFormat.Docx, data), page: 2).Find(word).YMin;
        double odt = PdfLayout.Words(PdfLayout.Pdf(definition, TemplateFormat.Odt, data), page: 2).Find(word).YMin;
        // DOCX carries a table's space before on a 1 pt paragraph, which stays (a known 1 pt difference, #296).
        double tolerance = kind == "table" ? 1.5 : 0.5;
        Assert.InRange(odt, docx - tolerance, docx + tolerance);
    }

    [Theory]
    [MemberData(nameof(Formats))]
    [Trait("Category", "LibreOffice")]
    public void LibreOffice_InheritedSpaceAfterIsKept(TemplateFormat format)
    {
        // DOCX in LibreOffice is the reference: Label keeps Body's 10 pt after.
        List<PdfLayout.Word> words = PdfLayout.Words(PdfLayout.Pdf(Define((_, c) => c.Paragraph(_label, "Bravo").Paragraph(_body, "Charlie")), format));
        double gap = words.Find("Charlie").YMin - words.Find("Bravo").YMin;
        Assert.InRange(gap, Reference(format, "Bravo", "Charlie") - 0.5, Reference(format, "Bravo", "Charlie") + 0.5);
    }

    [Theory]
    [MemberData(nameof(Formats))]
    [Trait("Category", "LibreOffice")]
    public void LibreOffice_HeadingAfterPageBreakStartsAtTheTop(TemplateFormat format)
    {
        TestDefinition definition = Define((t, c) => c.Paragraph(_body, "Alpha").PageBreak().If(t.Data["show"], b => b.Paragraph(_heading, "Echo")));
        double docx = PdfLayout.Words(PdfLayout.Pdf(definition, TemplateFormat.Docx, """{ "show": true }"""), page: 2).Find("Echo").YMin;
        double actual = PdfLayout.Words(PdfLayout.Pdf(definition, format, """{ "show": true }"""), page: 2).Find("Echo").YMin;
        Assert.InRange(actual, docx - 0.5, docx + 0.5);
    }

    private static double Reference(TemplateFormat format, string first, string second)
    {
        if (format == TemplateFormat.Docx)
        {
            // Body's 10 pt after, 10 pt text: the DOCX gap is the reference the ODT must meet.
            List<PdfLayout.Word> words = PdfLayout.Words(PdfLayout.Pdf(Define((_, c) => c.Paragraph(_label, first).Paragraph(_body, second)), TemplateFormat.Docx));
            return words.Find(second).YMin - words.Find(first).YMin;
        }

        return Reference(TemplateFormat.Docx, first, second);
    }

    private static XElement Properties(XDocument styles, string name) =>
        styles.Descendants(_style + "style").Single(s => s.Attribute(_style + "name")?.Value == name).Element(_style + "paragraph-properties")!;

    private static string ParagraphStyleName(GeneratedTemplate template, string text) =>
        BuilderHarness.ReadXml(template.Content.ToArray(), "content.xml").Descendants(_office + "text").First().Descendants()
            .First(e => (e.Name == _text + "p" || e.Name == _text + "h") && OdtDocumentVerifier.RenderText(e) == text)
            .Attribute(_text + "style-name")!.Value;

    private static XElement ParagraphStyle(GeneratedTemplate template, string text)
    {
        string name = ParagraphStyleName(template, text);
        return BuilderHarness.ReadXml(template.Content.ToArray(), "content.xml").Descendants(_style + "style").Single(s => s.Attribute(_style + "name")!.Value == name);
    }
}
