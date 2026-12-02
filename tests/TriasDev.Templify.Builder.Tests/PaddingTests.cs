// Copyright (c) 2026 TriasDev GmbH & Co. KG
// Licensed under the MIT License. See LICENSE file in the project root for full license information.

using System.Xml.Linq;
using TriasDev.Templify.Core;

namespace TriasDev.Templify.Builder.Tests;

/// <summary>#296 F2: padding per side for table styles, box styles and one cell.</summary>
public sealed class PaddingTests
{
    private static readonly XNamespace _w = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
    private static readonly XNamespace _style = "urn:oasis:names:tc:opendocument:xmlns:style:1.0";
    private static readonly XNamespace _fo = "urn:oasis:names:tc:opendocument:xmlns:xsl-fo-compatible:1.0";
    private static readonly XNamespace _table = "urn:oasis:names:tc:opendocument:xmlns:table:1.0";

    private static readonly TableStyleKey _grid = new TableStyleKey("Grid");
    private static readonly BoxStyleKey _panel = new BoxStyleKey("Panel");

    public static TheoryData<TemplateFormat> Formats => new TheoryData<TemplateFormat>(BuilderHarness.Formats);

    private static TestDefinition Define(Action<BlockComposer> content) => new TestDefinition(t =>
    {
        t.Styles(StyleSheet.Create(s =>
        {
            s.Table(_grid, g => g.CellPadding(8.Pt(), 6.Pt(), 9.Pt(), 6.Pt()));
            s.Box(_panel, b => b.Border(1.Pt(), Color.FromHex("C0C0C0")).Padding(12.Pt(), 12.Pt(), 6.Pt(), 12.Pt()));
        }));
        t.Content(content);
    });

    private static TestDefinition Grid(Action<CellComposer>? cell = null) => Define(c => c.Table(t =>
    {
        t.Style(_grid);
        t.Columns(cols => cols.Fixed(60.Mm()).Relative(1));
        t.Row(r => r.Cell(x =>
        {
            cell?.Invoke(x);
            x.Paragraph(p => p.Text("A").TabRight().Text("B"));
        }).Cell("other"));
    }));

    [Theory]
    [MemberData(nameof(Formats))]
    public void TableStylePadding_PerSide(TemplateFormat format)
    {
        TestDefinition definition = Grid();
        GeneratedTemplate template = BuilderHarness.Build(definition, format);
        BuilderHarness.AssertInvariants(definition, template);

        if (format == TemplateFormat.Docx)
        {
            XElement margins = Docx(template).Descendants(_w + "tblCellMar").Single();
            Assert.Equal(("160", "120", "180", "120"), (Width(margins, "top"), Width(margins, "left"), Width(margins, "bottom"), Width(margins, "right")));
        }
        else
        {
            Assert.All(OdtCellStyles(template), p => Assert.Equal(("8pt", "6pt", "9pt", "6pt"), Paddings(p)));
        }
    }

    [Theory]
    [MemberData(nameof(Formats))]
    public void CellPadding_OverridesTheTableStyle(TemplateFormat format)
    {
        TestDefinition definition = Grid(cell => cell.Padding(2.Pt(), 3.Pt(), 4.Pt(), 5.Pt()));
        GeneratedTemplate template = BuilderHarness.Build(definition, format);
        BuilderHarness.AssertInvariants(definition, template);

        if (format == TemplateFormat.Docx)
        {
            List<XElement> cells = Docx(template).Descendants(_w + "tc").ToList();
            XElement own = cells[0].Element(_w + "tcPr")!.Element(_w + "tcMar")!;
            Assert.Equal(("40", "100", "80", "60"), (Width(own, "top"), Width(own, "left"), Width(own, "bottom"), Width(own, "right")));
            Assert.Null(cells[1].Element(_w + "tcPr")!.Element(_w + "tcMar"));
        }
        else
        {
            List<XElement> styles = OdtCellStyles(template);
            Assert.Equal(("2pt", "3pt", "4pt", "5pt"), Paddings(styles[0]));
            Assert.Equal(("8pt", "6pt", "9pt", "6pt"), Paddings(styles[1]));
        }
    }

    [Theory]
    [MemberData(nameof(Formats))]
    public void BoxPadding_PerSide(TemplateFormat format)
    {
        TestDefinition definition = Define(c => c.Box(_panel, b => b.Paragraph("In the box")));
        GeneratedTemplate template = BuilderHarness.Build(definition, format);
        BuilderHarness.AssertInvariants(definition, template);

        if (format == TemplateFormat.Docx)
        {
            XElement margins = Docx(template).Descendants(_w + "tblCellMar").Single();
            Assert.Equal(("240", "240", "120", "240"), (Width(margins, "top"), Width(margins, "left"), Width(margins, "bottom"), Width(margins, "right")));
        }
        else
        {
            Assert.Equal(("12pt", "12pt", "6pt", "12pt"), Paddings(OdtCellStyles(template).Single()));
        }
    }

    [Fact]
    public void CellFrame_UsesTheCellsOwnPadding()
    {
        TestDefinition definition = Grid(cell => cell.Padding(2.Pt(), 10.Pt(), 4.Pt(), 20.Pt()));
        GeneratedTemplate template = BuilderHarness.Build(definition, TemplateFormat.Docx);
        XElement tab = Docx(template).Descendants(_w + "tab").First(t => t.Parent!.Name == _w + "tabs");
        Assert.Equal((60.Mm() - 20.Pt() - 10.Pt()).Twips.ToString(System.Globalization.CultureInfo.InvariantCulture), tab.Attribute(_w + "pos")!.Value);
    }

    [Fact]
    public void CellPadding_WiderThanColumn_IsABuildError()
    {
        TestDefinition definition = Grid(cell => cell.Padding(2.Pt(), 90.Pt(), 2.Pt(), 90.Pt()));
        TemplateBuildException error = Assert.Throws<TemplateBuildException>(() => BuilderHarness.Build(definition, TemplateFormat.Docx));
        Assert.Contains("padding", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("8pt 6pt 9pt", "8pt 6pt 9pt 6pt")]
    [InlineData("8pt 6pt 9pt 6pt", "8pt 6pt 9pt 6pt")]
    [InlineData("8pt 6pt", "8pt 6pt")]
    public void Json_Padding_RoundTrip(string given, string exported)
    {
        string json = $$"""
            {
              "templifyDefinition": 1,
              "identity": { "id": "padding", "version": 1 },
              "styles": {
                "table": { "Grid": { "cellPadding": "{{given}}" } },
                "box": { "Panel": { "padding": "{{given}}" } }
              },
              "content": [
                { "table": [ { "row": [ { "padding": "{{given}}", "content": "cell" } ] } ], "columns": [ 1 ], "style": "Grid" },
                { "box": [ "boxed" ], "style": "Panel" }
              ]
            }
            """;
        ITemplateDefinition imported = Json.TemplateJson.Import(json);
        GeneratedTemplate template = BuilderHarness.Build(imported, TemplateFormat.Docx);
        BuilderHarness.AssertInvariants(imported, template);
        string text = Json.TemplateJson.Export(imported, BuilderHarness.Options(TemplateFormat.Docx)).Json;
        Assert.Equal(3, text.Split("\"" + exported + "\"").Length - 1);
    }

    [Theory]
    [MemberData(nameof(Formats))]
    [Trait("Category", "LibreOffice")]
    public void LibreOffice_PaddingTopAndBottomDiffer(TemplateFormat format)
    {
        double TextTop(Length top, Length bottom)
        {
            TestDefinition definition = new TestDefinition(t =>
            {
                t.Styles(StyleSheet.Create(s => s.Box(_panel, b => b.Border(1.Pt(), Color.FromHex("C0C0C0")).Padding(top, 6.Pt(), bottom, 6.Pt()))));
                t.Content(c => c.Paragraph("Before").Box(_panel, b => b.Paragraph("Inside")));
            });
            List<PdfLayout.Word> words = PdfLayout.Words(PdfLayout.Pdf(definition, format));
            return words.Find("Inside").YMin - words.Find("Before").YMin;
        }

        Assert.InRange(TextTop(12.Pt(), 6.Pt()) - TextTop(6.Pt(), 12.Pt()), 5, 7);
    }

    private static XDocument Docx(GeneratedTemplate template) => BuilderHarness.ReadXml(template.Content.ToArray(), "word/document.xml");

    private static string Width(XElement margins, string side) => margins.Element(_w + side)!.Attribute(_w + "w")!.Value;

    /// <summary>The cell styles of the body's cells, in document order.</summary>
    private static List<XElement> OdtCellStyles(GeneratedTemplate template)
    {
        XDocument content = BuilderHarness.ReadXml(template.Content.ToArray(), "content.xml");
        return content.Descendants(_table + "table-cell")
            .Select(c => c.Attribute(_table + "style-name")!.Value)
            .Select(name => content.Descendants(_style + "style").Single(s => s.Attribute(_style + "name")!.Value == name).Element(_style + "table-cell-properties")!)
            .ToList();
    }

    private static (string Top, string Right, string Bottom, string Left) Paddings(XElement properties) =>
        (properties.Attribute(_fo + "padding-top")!.Value, properties.Attribute(_fo + "padding-right")!.Value, properties.Attribute(_fo + "padding-bottom")!.Value, properties.Attribute(_fo + "padding-left")!.Value);
}
