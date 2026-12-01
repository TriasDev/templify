// Copyright (c) 2026 TriasDev GmbH & Co. KG
// Licensed under the MIT License. See LICENSE file in the project root for full license information.

using System.Globalization;
using System.Xml.Linq;
using TriasDev.Templify.Core;

namespace TriasDev.Templify.Builder.Tests;

/// <summary>#296 F2/F3: a table stepped in from the start of its frame, and space before a table.</summary>
public sealed class TableIndentTests
{
    private static readonly XNamespace _w = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
    private static readonly XNamespace _style = "urn:oasis:names:tc:opendocument:xmlns:style:1.0";
    private static readonly XNamespace _fo = "urn:oasis:names:tc:opendocument:xmlns:xsl-fo-compatible:1.0";
    private static readonly XNamespace _table = "urn:oasis:names:tc:opendocument:xmlns:table:1.0";

    private static readonly Length _frame = 160.Mm();

    public static TheoryData<TemplateFormat> Formats => new TheoryData<TemplateFormat>(BuilderHarness.Formats);

    private static TestDefinition Define(Action<TableComposer> options) => new TestDefinition(t => t.Content(c => c
        .Paragraph("Before")
        .Table(tb =>
        {
            options(tb);
            tb.Columns(cols => cols.Relative(1).Relative(1));
            tb.Row(r => r.Cell("Inside").Cell("other"));
        })));

    [Theory]
    [MemberData(nameof(Formats))]
    public void Indent_NarrowsTheColumns(TemplateFormat format)
    {
        TestDefinition definition = Define(t => t.Indent(6.Mm()));
        GeneratedTemplate template = BuilderHarness.Build(definition, format);
        BuilderHarness.AssertInvariants(definition, template);

        if (format == TemplateFormat.Docx)
        {
            XDocument document = Docx(template);
            XElement indent = document.Descendants(_w + "tblInd").Single();
            // tblInd places the first cell's text (legacy layout): the indent plus the default left cell margin.
            Assert.Equal(((6.Mm() + 5.4.Pt()).Twips.ToString(CultureInfo.InvariantCulture), "dxa"), (indent.Attribute(_w + "w")!.Value, indent.Attribute(_w + "type")!.Value));
            int sum = document.Descendants(_w + "gridCol").Sum(c => int.Parse(c.Attribute(_w + "w")!.Value, CultureInfo.InvariantCulture));
            Assert.InRange(sum, (_frame - 6.Mm()).Twips - 1, (_frame - 6.Mm()).Twips + 1);
        }
        else
        {
            XElement properties = OdtTableProperties(template);
            Assert.Equal(6.Mm().ToString(), properties.Attribute(_fo + "margin-left")!.Value);
            double width = double.Parse(properties.Attribute(_style + "width")!.Value.TrimEnd('p', 't'), CultureInfo.InvariantCulture);
            Assert.InRange(width, (_frame - 6.Mm()).Points - 0.01, (_frame - 6.Mm()).Points + 0.01);
        }
    }

    [Fact]
    public void Indent_NotSmallerThanFrame_IsABuildError()
    {
        TemplateBuildException error = Assert.Throws<TemplateBuildException>(() => BuilderHarness.Build(Define(t => t.Indent(_frame)), TemplateFormat.Docx));
        Assert.Contains("TB7002", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Indent_Negative_Throws() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => BuilderHarness.Build(Define(t => t.Indent(-1.Mm())), TemplateFormat.Docx));

    [Theory]
    [MemberData(nameof(Formats))]
    public void SpaceBefore_DocxParagraphBefore_OdtMarginTop(TemplateFormat format)
    {
        TestDefinition definition = Define(t => t.SpaceBefore(17.Pt()));
        GeneratedTemplate template = BuilderHarness.Build(definition, format);
        BuilderHarness.AssertInvariants(definition, template);

        if (format == TemplateFormat.Docx)
        {
            XElement before = Docx(template).Descendants(_w + "tbl").Single().ElementsBeforeSelf(_w + "p").Last();
            Assert.Equal("340", before.Element(_w + "pPr")!.Element(_w + "spacing")!.Attribute(_w + "before")!.Value);
            Assert.Empty(before.Elements(_w + "r"));
        }
        else
        {
            Assert.Equal("17pt", OdtTableProperties(template).Attribute(_fo + "margin-top")!.Value);
        }
    }

    [Theory]
    [MemberData(nameof(Formats))]
    public void Json_IndentSpaceBefore_RoundTrip(TemplateFormat format)
    {
        const string json = """
            {
              "templifyDefinition": 1,
              "identity": { "id": "indent", "version": 1 },
              "content": [ "Before", { "columns": [ 1 ], "indent": "6mm", "spaceBefore": "17pt", "table": [ { "row": [ "cell" ] } ] } ]
            }
            """;
        ITemplateDefinition imported = Json.TemplateJson.Import(json);
        GeneratedTemplate template = BuilderHarness.Build(imported, format);
        BuilderHarness.AssertInvariants(imported, template);
        string exported = Json.TemplateJson.Export(imported, BuilderHarness.Options(format)).Json;
        Assert.Contains("\"indent\": \"6mm\"", exported, StringComparison.Ordinal);
        Assert.Contains("\"spaceBefore\": \"17pt\"", exported, StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(Formats))]
    [Trait("Category", "LibreOffice")]
    public void LibreOffice_IndentMovesTheText(TemplateFormat format)
    {
        double Start(Length? indent) => PdfLayout.Words(PdfLayout.Pdf(Define(t =>
        {
            if (indent is { } value)
            {
                t.Indent(value);
            }
        }), format)).Find("Inside").XMin;

        Assert.InRange(Start(6.Mm()) - Start(null), 17.0 - 1.5, 17.0 + 1.5);
    }

    [Theory]
    [MemberData(nameof(Formats))]
    [Trait("Category", "LibreOffice")]
    public void LibreOffice_SpaceBeforeMovesTheTable(TemplateFormat format)
    {
        double Gap(bool space)
        {
            List<PdfLayout.Word> words = PdfLayout.Words(PdfLayout.Pdf(Define(t =>
            {
                if (space)
                {
                    t.SpaceBefore(17.Pt());
                }
            }), format));
            return words.Find("Inside").YMin - words.Find("Before").YMin;
        }

        // DOCX carries the space on a 1 pt paragraph, as it does the space after.
        Assert.InRange(Gap(space: true) - Gap(space: false), 16, 19);
    }

    private static XDocument Docx(GeneratedTemplate template) => BuilderHarness.ReadXml(template.Content.ToArray(), "word/document.xml");

    private static XElement OdtTableProperties(GeneratedTemplate template)
    {
        XDocument content = BuilderHarness.ReadXml(template.Content.ToArray(), "content.xml");
        string name = content.Descendants(_table + "table").Single().Attribute(_table + "style-name")!.Value;
        return content.Descendants(_style + "style").Single(s => s.Attribute(_style + "name")!.Value == name).Element(_style + "table-properties")!;
    }
}
