// Copyright (c) 2026 TriasDev GmbH & Co. KG
// Licensed under the MIT License. See LICENSE file in the project root for full license information.

using System.Xml.Linq;
using TriasDev.Templify.Core;

namespace TriasDev.Templify.Builder.Tests;

/// <summary>#296 F8: a rule shorter than its frame; a bottom border on a paragraph style.</summary>
public sealed class RuleBorderTests
{
    private static readonly XNamespace _w = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
    private static readonly XNamespace _style = "urn:oasis:names:tc:opendocument:xmlns:style:1.0";
    private static readonly XNamespace _fo = "urn:oasis:names:tc:opendocument:xmlns:xsl-fo-compatible:1.0";
    private static readonly XNamespace _text = "urn:oasis:names:tc:opendocument:xmlns:text:1.0";
    private static readonly XNamespace _office = "urn:oasis:names:tc:opendocument:xmlns:office:1.0";

    private static readonly Color _ink = Color.FromHex("1A1A1A");
    private static readonly ParagraphStyleKey _runHead = new ParagraphStyleKey("RunHead", "Running Head");

    public static TheoryData<TemplateFormat> Formats => new TheoryData<TemplateFormat>(BuilderHarness.Formats);

    private static TestDefinition ShortRule(Length width) => new TestDefinition(t => t.Content(c => c
        .Paragraph("Title")
        .Rule(1.5.Pt(), _ink, Length.Zero, 14.Pt(), width)));

    [Theory]
    [MemberData(nameof(Formats))]
    public void ShortRule_IndentsTheEnd(TemplateFormat format)
    {
        TestDefinition definition = ShortRule(12.Mm());
        GeneratedTemplate template = BuilderHarness.Build(definition, format);
        BuilderHarness.AssertInvariants(definition, template);
        Length end = new PageSetupProbe().FrameWidth - 12.Mm();

        if (format == TemplateFormat.Docx)
        {
            XElement rule = BuilderHarness.ReadXml(template.Content.ToArray(), "word/document.xml").Root!.Element(_w + "body")!.Elements(_w + "p").ElementAt(1);
            Assert.Equal(end.Twips.ToString(System.Globalization.CultureInfo.InvariantCulture), rule.Element(_w + "pPr")!.Element(_w + "ind")!.Attribute(_w + "right")!.Value);
        }
        else
        {
            XDocument content = BuilderHarness.ReadXml(template.Content.ToArray(), "content.xml");
            XElement rule = content.Descendants(_office + "text").First().Elements(_text + "p").ElementAt(1);
            string name = rule.Attribute(_text + "style-name")!.Value;
            XElement properties = content.Descendants(_style + "style").Single(s => s.Attribute(_style + "name")!.Value == name).Element(_style + "paragraph-properties")!;
            Assert.Equal(end.ToString(), properties.Attribute(_fo + "margin-right")!.Value);
        }
    }

    [Fact]
    public void ShortRule_WiderThanFrame_IsABuildError()
    {
        TemplateBuildException error = Assert.Throws<TemplateBuildException>(() => BuilderHarness.Build(ShortRule(200.Mm()), TemplateFormat.Docx));
        Assert.Contains("rule", error.Message, StringComparison.Ordinal);
        Assert.Contains("TB", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ShortRule_InACell_IsCheckedAgainstTheCell()
    {
        TestDefinition definition = new TestDefinition(t => t.Content(c => c.Table(tb =>
        {
            tb.Columns(cols => cols.Fixed(30.Mm()).Relative(1));
            tb.Row(r => r.Cell(cell => cell.Rule(1.Pt(), _ink, Length.Zero, Length.Zero, 40.Mm())).Cell("x"));
        })));
        Assert.Throws<TemplateBuildException>(() => BuilderHarness.Build(definition, TemplateFormat.Docx));
    }

    [Fact]
    public void ShortRule_BadWidth_Throws() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => BuilderHarness.Build(ShortRule(Length.Zero), TemplateFormat.Docx));

    [Theory]
    [MemberData(nameof(Formats))]
    public void StyleBorderBottom_IsWritten(TemplateFormat format)
    {
        TestDefinition definition = new TestDefinition(t =>
        {
            t.Styles(StyleSheet.Create(s => s.Paragraph(_runHead, p => p.Size(8.Pt()).BorderBottom(0.75.Pt(), Color.FromHex("C8C8C8"), 3.Pt()))));
            t.Content(c => c.Paragraph(_runHead, "Head"));
        });
        GeneratedTemplate template = BuilderHarness.Build(definition, format);
        BuilderHarness.AssertInvariants(definition, template);

        if (format == TemplateFormat.Docx)
        {
            XElement style = BuilderHarness.ReadXml(template.Content.ToArray(), "word/styles.xml").Descendants(_w + "style").Single(s => s.Attribute(_w + "styleId")?.Value == "RunHead");
            XElement bottom = style.Element(_w + "pPr")!.Element(_w + "pBdr")!.Element(_w + "bottom")!;
            Assert.Equal(("single", "6", "3", "C8C8C8"), (bottom.Attribute(_w + "val")!.Value, bottom.Attribute(_w + "sz")!.Value, bottom.Attribute(_w + "space")!.Value, bottom.Attribute(_w + "color")!.Value));
        }
        else
        {
            XElement style = BuilderHarness.ReadXml(template.Content.ToArray(), "styles.xml").Descendants(_style + "style").Single(s => s.Attribute(_style + "name")?.Value == "RunHead");
            XElement properties = style.Element(_style + "paragraph-properties")!;
            Assert.Equal("0.75pt solid #c8c8c8", properties.Attribute(_fo + "border-bottom")!.Value);
            Assert.Equal("3pt", properties.Attribute(_fo + "padding-bottom")!.Value);
        }
    }

    [Theory]
    [MemberData(nameof(Formats))]
    public void Json_RuleWidthAndBorderBottom_RoundTrip(TemplateFormat format)
    {
        const string json = """
            {
              "templifyDefinition": 1,
              "identity": { "id": "rules", "version": 1 },
              "styles": { "paragraph": { "RunHead": { "name": "Running Head", "borderBottom": "0.75pt #C8C8C8", "borderBottomSpace": "3pt" } } },
              "content": [
                { "style": "RunHead", "paragraph": "Head" },
                { "rule": { "line": "1.5pt #1A1A1A", "spaceAbove": "0pt", "spaceBelow": "14pt", "width": "12mm" } }
              ]
            }
            """;
        ITemplateDefinition imported = Json.TemplateJson.Import(json);
        GeneratedTemplate template = BuilderHarness.Build(imported, format);
        BuilderHarness.AssertInvariants(imported, template);
        string exported = Json.TemplateJson.Export(imported, BuilderHarness.Options(format)).Json;
        Assert.Contains("\"borderBottomSpace\": \"3pt\"", exported, StringComparison.Ordinal);
        Assert.Contains("\"width\": \"12mm\"", exported, StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(Formats))]
    [Trait("Category", "LibreOffice")]
    public void LibreOffice_ShortRuleEndsAtItsWidth(TemplateFormat format)
    {
        PdfLayout.Ink ink = PdfLayout.Pixels(PdfLayout.Pdf(ShortRule(12.Mm()), format));

        // The longest horizontal run of ink on the page is the rule: 12 mm = 34.0 pt.
        int longest = Enumerable.Range(0, ink.Height).SelectMany(ink.Runs).Max(r => r.Last - r.First + 1);
        Assert.InRange(ink.Points(longest), 34.0 - 1.5, 34.0 + 1.5);
    }

    /// <summary>The default page's frame: A4 minus the default side margins.</summary>
    private sealed class PageSetupProbe
    {
        public Length FrameWidth => 210.Mm() - 25.Mm() - 25.Mm();
    }
}
