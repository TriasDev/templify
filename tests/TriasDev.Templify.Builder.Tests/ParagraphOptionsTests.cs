// Copyright (c) 2026 TriasDev GmbH & Co. KG
// Licensed under the MIT License. See LICENSE file in the project root for full license information.

using System.Xml.Linq;
using TriasDev.Templify.Core;
using TriasDev.Templify.Tests.Helpers;

namespace TriasDev.Templify.Builder.Tests;

/// <summary>#296 F3: space before/after and keep options on one paragraph, without a style of their own.</summary>
public sealed class ParagraphOptionsTests
{
    private static readonly XNamespace _w = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
    private static readonly XNamespace _style = "urn:oasis:names:tc:opendocument:xmlns:style:1.0";
    private static readonly XNamespace _fo = "urn:oasis:names:tc:opendocument:xmlns:xsl-fo-compatible:1.0";
    private static readonly XNamespace _text = "urn:oasis:names:tc:opendocument:xmlns:text:1.0";
    private static readonly XNamespace _office = "urn:oasis:names:tc:opendocument:xmlns:office:1.0";

    private static readonly ParagraphStyleKey _label = new ParagraphStyleKey("Label", "Label");
    private static readonly ParagraphStyleKey _body = new ParagraphStyleKey("Body", "Body");
    private static readonly TableStyleKey _grid = new TableStyleKey("Grid");

    public static TheoryData<TemplateFormat> Formats => new TheoryData<TemplateFormat>(BuilderHarness.Formats);

    private static StyleSheet Sheet() => StyleSheet.Create(s =>
    {
        s.Paragraph(_body, p => p.Size(10.Pt()).SpaceAfter(6.Pt()));
        s.Paragraph(_label, p => p.BasedOn(_body).SpaceAfter(4.Pt()));
        s.Table(_grid, t => t.ParagraphStyle(_label));
    });

    private static TestDefinition Define(Action<BlockComposer> content) => new TestDefinition(t =>
    {
        t.Styles(Sheet());
        t.Content(content);
    });

    [Theory]
    [MemberData(nameof(Formats))]
    public void Options_AreWrittenAsDirectParagraphProperties(TemplateFormat format)
    {
        TestDefinition definition = Define(c => c.Paragraph(_label, "Label", p => p.SpaceBefore(7.Pt()).KeepWithNext()));
        GeneratedTemplate template = BuilderHarness.Build(definition, format);
        BuilderHarness.AssertInvariants(definition, template);

        if (format == TemplateFormat.Docx)
        {
            XElement properties = DocxParagraph(template, "Label").Element(_w + "pPr")!;
            Assert.Equal(new[] { "pStyle", "keepNext", "spacing" }, properties.Elements().Select(e => e.Name.LocalName));
            Assert.Equal("Label", properties.Element(_w + "pStyle")!.Attribute(_w + "val")!.Value);
            XElement spacing = properties.Element(_w + "spacing")!;
            Assert.Equal("140", spacing.Attribute(_w + "before")!.Value);
            Assert.Null(spacing.Attribute(_w + "after"));
        }
        else
        {
            XElement style = OdtParagraphStyle(template, "Label");
            Assert.Equal("Label", style.Attribute(_style + "parent-style-name")!.Value);
            XElement properties = style.Element(_style + "paragraph-properties")!;
            Assert.Equal("always", properties.Attribute(_fo + "keep-with-next")!.Value);
            Assert.Equal("7pt", properties.Attribute(_fo + "margin-top")!.Value);

            // LibreOffice reads top and bottom margin as one item: the other one is restated from the style.
            Assert.Equal("4pt", properties.Attribute(_fo + "margin-bottom")!.Value);
        }
    }

    [Theory]
    [MemberData(nameof(Formats))]
    public void Options_SurviveStyleInheritance(TemplateFormat format)
    {
        TestDefinition definition = Define(c => c.Table(t =>
        {
            t.Style(_grid);
            t.Columns(cols => cols.Relative(1));
            t.Row(r => r.Cell(cell => cell.Paragraph(null, "Inherited", p => p.KeepLinesTogether().SpaceAfter(2.Pt()))));
        }));
        GeneratedTemplate template = BuilderHarness.Build(definition, format);
        BuilderHarness.AssertInvariants(definition, template);

        if (format == TemplateFormat.Docx)
        {
            XElement properties = DocxParagraph(template, "Inherited").Element(_w + "pPr")!;
            Assert.Equal("Label", properties.Element(_w + "pStyle")!.Attribute(_w + "val")!.Value);
            Assert.NotNull(properties.Element(_w + "keepLines"));
            Assert.Equal("40", properties.Element(_w + "spacing")!.Attribute(_w + "after")!.Value);
        }
        else
        {
            XElement style = OdtParagraphStyle(template, "Inherited");
            Assert.Equal("Label", style.Attribute(_style + "parent-style-name")!.Value);
            XElement properties = style.Element(_style + "paragraph-properties")!;
            Assert.Equal("always", properties.Attribute(_fo + "keep-together")!.Value);
            Assert.Equal("2pt", properties.Attribute(_fo + "margin-bottom")!.Value);
            Assert.Equal("0pt", properties.Attribute(_fo + "margin-top")!.Value);
        }
    }

    [Fact]
    public void Odt_RightTabAndOptions_ShareOneAutomaticStyle()
    {
        TestDefinition definition = Define(c => c.Paragraph(_label, x => x.Text("Left").TabRight().Text("Right"), p => p.KeepWithNext()));
        GeneratedTemplate template = BuilderHarness.Build(definition, TemplateFormat.Odt);
        BuilderHarness.AssertInvariants(definition, template);

        XElement properties = OdtParagraphStyle(template, "Left").Element(_style + "paragraph-properties")!;
        Assert.Equal("always", properties.Attribute(_fo + "keep-with-next")!.Value);
        Assert.Equal("right", properties.Element(_style + "tab-stops")!.Element(_style + "tab-stop")!.Attribute(_style + "type")!.Value);
    }

    [Theory]
    [MemberData(nameof(Formats))]
    public void EmptyOptions_BuildLikeNoOptions(TemplateFormat format)
    {
        GeneratedTemplate with = BuilderHarness.Build(Define(c => c.Paragraph(_label, "Text", p => { })), format);
        GeneratedTemplate without = BuilderHarness.Build(Define(c => c.Paragraph(_label, "Text")), format);
        Assert.Equal(without.ContentHash, with.ContentHash);
    }

    [Fact]
    public void NegativeSpace_Throws()
    {
        TestDefinition before = Define(c => c.Paragraph(_label, "x", p => p.SpaceBefore(-1.Pt())));
        TestDefinition after = Define(c => c.Paragraph(_label, "x", p => p.SpaceAfter(-1.Pt())));
        Assert.Throws<ArgumentOutOfRangeException>(() => BuilderHarness.Build(before, TemplateFormat.Docx));
        Assert.Throws<ArgumentOutOfRangeException>(() => BuilderHarness.Build(after, TemplateFormat.Docx));
    }

    [Theory]
    [MemberData(nameof(Formats))]
    public void Json_ParagraphOptions_RoundTrip(TemplateFormat format)
    {
        const string json = """
            {
              "templifyDefinition": 1,
              "identity": { "id": "options", "version": 1 },
              "styles": { "paragraph": { "Label": { "size": "10pt", "spaceAfter": "4pt" } } },
              "content": [
                { "style": "Label", "paragraph": "Label", "spaceBefore": "7pt", "spaceAfter": "3pt", "keepWithNext": true, "keepLinesTogether": true },
                { "paragraph": "Plain", "keepWithNext": true }
              ]
            }
            """;
        ITemplateDefinition imported = Json.TemplateJson.Import(json);
        GeneratedTemplate template = BuilderHarness.Build(imported, format);
        BuilderHarness.AssertInvariants(imported, template);

        string exported = Json.TemplateJson.Export(imported, BuilderHarness.Options(format)).Json;
        Assert.Contains("\"spaceBefore\": \"7pt\"", exported, StringComparison.Ordinal);
        Assert.Contains("\"keepLinesTogether\": true", exported, StringComparison.Ordinal);
        Assert.Contains("\"paragraph\": \"Plain\"", exported, StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(Formats))]
    [Trait("Category", "LibreOffice")]
    public void LibreOffice_SpaceBeforeMovesTheParagraph(TemplateFormat format)
    {
        double Gap(Action<ParagraphOptions>? options)
        {
            TestDefinition definition = Define(c =>
            {
                c.Paragraph(_body, "First");
                if (options is null)
                {
                    c.Paragraph(_body, "Second");
                }
                else
                {
                    c.Paragraph(_body, "Second", options);
                }
            });
            List<PdfLayout.Word> words = PdfLayout.Words(PdfLayout.Pdf(definition, format));
            return words.Find("Second").YMin - words.Find("First").YMin;
        }

        Assert.InRange(Gap(p => p.SpaceBefore(20.Pt())) - Gap(null), 19, 21);
    }

    private static XElement DocxParagraph(GeneratedTemplate template, string text) =>
        BuilderHarness.ReadXml(template.Content.ToArray(), "word/document.xml").Descendants(_w + "p")
            .First(p => string.Concat(p.Descendants(_w + "t").Select(t => t.Value)).StartsWith(text, StringComparison.Ordinal));

    private static XElement OdtParagraphStyle(GeneratedTemplate template, string text)
    {
        XDocument content = BuilderHarness.ReadXml(template.Content.ToArray(), "content.xml");
        XElement paragraph = content.Descendants(_office + "text").First().Descendants()
            .First(e => (e.Name == _text + "p" || e.Name == _text + "h") && OdtDocumentVerifier.RenderText(e).StartsWith(text, StringComparison.Ordinal));
        string name = paragraph.Attribute(_text + "style-name")!.Value;
        return content.Descendants(_style + "style").Single(s => s.Attribute(_style + "name")!.Value == name);
    }
}
