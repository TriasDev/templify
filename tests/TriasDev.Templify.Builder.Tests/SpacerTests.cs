// Copyright (c) 2026 TriasDev GmbH & Co. KG
// Licensed under the MIT License. See LICENSE file in the project root for full license information.

using System.Xml.Linq;
using TriasDev.Templify.Core;

namespace TriasDev.Templify.Builder.Tests;

/// <summary>#296 F3: vertical space of a given height without a style of its own.</summary>
public sealed class SpacerTests
{
    private static readonly XNamespace _w = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
    private static readonly XNamespace _style = "urn:oasis:names:tc:opendocument:xmlns:style:1.0";
    private static readonly XNamespace _fo = "urn:oasis:names:tc:opendocument:xmlns:xsl-fo-compatible:1.0";
    private static readonly XNamespace _text = "urn:oasis:names:tc:opendocument:xmlns:text:1.0";
    private static readonly XNamespace _office = "urn:oasis:names:tc:opendocument:xmlns:office:1.0";

    public static TheoryData<TemplateFormat> Formats => new TheoryData<TemplateFormat>(BuilderHarness.Formats);

    private static TestDefinition Define(Action<BlockComposer> content) => new TestDefinition(t => t.Content(content));

    [Theory]
    [MemberData(nameof(Formats))]
    public void Spacer_IsAnEmptyParagraphOfExactHeight(TemplateFormat format)
    {
        TestDefinition definition = Define(c => c.Paragraph("Above").Spacer(14.Pt()).Paragraph("Below"));
        GeneratedTemplate template = BuilderHarness.Build(definition, format);
        BuilderHarness.AssertInvariants(definition, template);

        if (format == TemplateFormat.Docx)
        {
            XElement spacer = BuilderHarness.ReadXml(template.Content.ToArray(), "word/document.xml").Root!.Element(_w + "body")!.Elements(_w + "p").ElementAt(1);
            XElement properties = spacer.Element(_w + "pPr")!;
            Assert.Null(properties.Element(_w + "pStyle"));
            Assert.Empty(spacer.Elements(_w + "r"));
            XElement spacing = properties.Element(_w + "spacing")!;
            Assert.Equal(("0", "0", "280", "exact"), (spacing.Attribute(_w + "before")!.Value, spacing.Attribute(_w + "after")!.Value, spacing.Attribute(_w + "line")!.Value, spacing.Attribute(_w + "lineRule")!.Value));
        }
        else
        {
            XDocument content = BuilderHarness.ReadXml(template.Content.ToArray(), "content.xml");
            XElement spacer = content.Descendants(_office + "text").First().Elements(_text + "p").ElementAt(1);
            Assert.Empty(spacer.Nodes());
            string name = spacer.Attribute(_text + "style-name")!.Value;
            XElement properties = content.Descendants(_style + "style").Single(s => s.Attribute(_style + "name")!.Value == name).Element(_style + "paragraph-properties")!;
            Assert.Equal(("0pt", "0pt", "14pt"), (properties.Attribute(_fo + "margin-top")!.Value, properties.Attribute(_fo + "margin-bottom")!.Value, properties.Attribute(_fo + "line-height")!.Value));
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(73)]
    public void Spacer_OutOfRange_Throws(double points) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => BuilderHarness.Build(Define(c => c.Spacer(points.Pt())), TemplateFormat.Docx));

    [Theory]
    [MemberData(nameof(Formats))]
    public void Json_Spacer_RoundTrip(TemplateFormat format)
    {
        const string json = """
            {
              "templifyDefinition": 1,
              "identity": { "id": "spacer", "version": 1 },
              "content": [ "Above", { "spacer": "14pt" }, "Below" ]
            }
            """;
        ITemplateDefinition imported = Json.TemplateJson.Import(json);
        GeneratedTemplate template = BuilderHarness.Build(imported, format);
        BuilderHarness.AssertInvariants(imported, template);
        Assert.Contains("{\"spacer\": \"14pt\"}", Json.TemplateJson.Export(imported, BuilderHarness.Options(format)).Json, StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(Formats))]
    public void Spacer_EndsACellAsAParagraph(TemplateFormat format)
    {
        TestDefinition definition = Define(c => c.Table(t =>
        {
            t.Columns(cols => cols.Relative(1));
            t.Row(r => r.Cell(cell => cell.Table(inner =>
            {
                inner.Columns(cols => cols.Relative(1));
                inner.Row(ir => ir.Cell("inner"));
            }).Spacer(6.Pt())));
        }));
        GeneratedTemplate template = BuilderHarness.Build(definition, format);
        BuilderHarness.AssertInvariants(definition, template);
        string main = BuilderHarness.ReadXml(template.Content.ToArray(), BuilderHarness.MainPart(format)).ToString();
        Assert.DoesNotContain("TemplifySpacer", main, StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(Formats))]
    [Trait("Category", "LibreOffice")]
    public void LibreOffice_SpacerHeight(TemplateFormat format)
    {
        double Gap(bool spacer)
        {
            TestDefinition definition = Define(c =>
            {
                c.Paragraph("Above");
                if (spacer)
                {
                    c.Spacer(14.Pt());
                }

                c.Paragraph("Below");
            });
            List<PdfLayout.Word> words = PdfLayout.Words(PdfLayout.Pdf(definition, format));
            return words.Find("Below").YMin - words.Find("Above").YMin;
        }

        Assert.InRange(Gap(spacer: true) - Gap(spacer: false), 13, 15);
    }
}
