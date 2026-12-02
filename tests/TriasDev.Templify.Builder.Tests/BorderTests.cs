// Copyright (c) 2026 TriasDev GmbH & Co. KG
// Licensed under the MIT License. See LICENSE file in the project root for full license information.

using System.Xml.Linq;
using TriasDev.Templify.Core;

namespace TriasDev.Templify.Builder.Tests;

/// <summary>#296 F2: borders per side — the outer edges of a table style, and one cell's own lines.</summary>
public sealed class BorderTests
{
    private static readonly XNamespace _w = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
    private static readonly XNamespace _style = "urn:oasis:names:tc:opendocument:xmlns:style:1.0";
    private static readonly XNamespace _fo = "urn:oasis:names:tc:opendocument:xmlns:xsl-fo-compatible:1.0";
    private static readonly XNamespace _table = "urn:oasis:names:tc:opendocument:xmlns:table:1.0";

    private static readonly TableStyleKey _marked = new TableStyleKey("Marked");
    private static readonly Color _line = Color.FromHex("1F3864");
    private static readonly Color _tone = Color.FromHex("C00000");

    public static TheoryData<TemplateFormat> Formats => new TheoryData<TemplateFormat>(BuilderHarness.Formats);

    private static TestDefinition Define(Action<TableStyleComposer> style, Action<TableComposer> table) => new TestDefinition(t =>
    {
        t.Styles(StyleSheet.Create(s => s.Table(_marked, style)));
        t.Content(c => c.Table(tb =>
        {
            tb.Style(_marked);
            table(tb);
        }));
    });

    private static void ThreeByTwo(TableComposer t, Action<CellComposer>? middle = null)
    {
        t.Columns(cols => cols.Relative(1).Relative(1).Relative(1));
        t.Row(r => r.Cell("a1").Cell(c =>
        {
            middle?.Invoke(c);
            c.Paragraph("b1");
        }).Cell("c1"));
        t.Row(r => r.Cell("a2").Cell("b2").Cell("c2"));
    }

    [Theory]
    [MemberData(nameof(Formats))]
    public void TableTopRuleOnly(TemplateFormat format)
    {
        TestDefinition definition = Define(s => s.OuterBorder(Sides.Top, 0.75.Pt(), _line).RowRule(0.5.Pt(), Color.FromHex("D0D0D0")), t => ThreeByTwo(t));
        GeneratedTemplate template = BuilderHarness.Build(definition, format);
        BuilderHarness.AssertInvariants(definition, template);

        if (format == TemplateFormat.Docx)
        {
            XElement borders = Docx(template).Descendants(_w + "tblBorders").Single();
            Assert.Equal("single", Val(borders, "top"));
            Assert.Equal(("nil", "nil", "nil"), (Val(borders, "left"), Val(borders, "bottom"), Val(borders, "right")));
            Assert.Equal("single", Val(borders, "insideH"));
        }
        else
        {
            List<List<XElement>> cells = OdtCells(template);
            Assert.All(cells[0], c => Assert.Equal("0.75pt solid #1f3864", c.Attribute(_fo + "border-top")!.Value));
            Assert.All(cells[1], c => Assert.Equal("none", c.Attribute(_fo + "border-bottom")!.Value));
            Assert.All(cells.SelectMany(r => r), c => Assert.Equal("none", c.Attribute(_fo + "border-left")!.Value));
        }
    }

    [Theory]
    [MemberData(nameof(Formats))]
    public void CellLeftBorder(TemplateFormat format)
    {
        TestDefinition definition = Define(s => s.RowRule(0.5.Pt(), Color.FromHex("D0D0D0")), t => ThreeByTwo(t, c => c.Border(Sides.Left, 0.75.Pt(), _line)));
        GeneratedTemplate template = BuilderHarness.Build(definition, format);
        BuilderHarness.AssertInvariants(definition, template);

        if (format == TemplateFormat.Docx)
        {
            List<XElement> cells = Docx(template).Descendants(_w + "tc").ToList();
            XElement own = cells[1].Element(_w + "tcPr")!.Element(_w + "tcBorders")!;
            Assert.Equal(new[] { "left" }, own.Elements().Select(e => e.Name.LocalName));
            Assert.Equal(("single", "6", "1F3864"), (Val(own, "left"), own.Element(_w + "left")!.Attribute(_w + "sz")!.Value, own.Element(_w + "left")!.Attribute(_w + "color")!.Value));
            Assert.All(cells.Where((_, i) => i != 1), c => Assert.Null(c.Element(_w + "tcPr")!.Element(_w + "tcBorders")));
        }
        else
        {
            List<List<XElement>> cells = OdtCells(template);
            Assert.Equal("0.75pt solid #1f3864", cells[0][1].Attribute(_fo + "border-left")!.Value);
            Assert.Equal("none", cells[0][0].Attribute(_fo + "border-left")!.Value);
            Assert.Equal("none", cells[1][1].Attribute(_fo + "border-left")!.Value);
        }
    }

    [Theory]
    [MemberData(nameof(Formats))]
    public void CellFrameOfItsOwn(TemplateFormat format)
    {
        TestDefinition definition = Define(s => s.RowRule(0.5.Pt(), Color.FromHex("D0D0D0")), t => ThreeByTwo(t, c => c.Border(Sides.All, 1.Pt(), _tone)));
        GeneratedTemplate template = BuilderHarness.Build(definition, format);
        BuilderHarness.AssertInvariants(definition, template);

        if (format == TemplateFormat.Docx)
        {
            XElement own = Docx(template).Descendants(_w + "tc").ElementAt(1).Element(_w + "tcPr")!.Element(_w + "tcBorders")!;
            Assert.Equal(new[] { "top", "left", "bottom", "right" }, own.Elements().Select(e => e.Name.LocalName));
            Assert.All(own.Elements(), e => Assert.Equal("C00000", e.Attribute(_w + "color")!.Value));
        }
        else
        {
            XElement middle = OdtCells(template)[0][1];
            Assert.All(new[] { "border-top", "border-right", "border-bottom", "border-left" }, side => Assert.Equal("1pt solid #c00000", middle.Attribute(_fo + side)!.Value));
        }
    }

    [Theory]
    [MemberData(nameof(Formats))]
    public void HeaderCellOwnBottom_WinsOverHeaderRule(TemplateFormat format)
    {
        TestDefinition definition = Define(s => s.HeaderRule(0.5.Pt(), Color.FromHex("808080")), t =>
        {
            t.Columns(cols => cols.Relative(1).Relative(1));
            t.HeaderRow(r => r.Cell(c => c.Border(Sides.Bottom, 2.Pt(), _tone).Paragraph("H1")).Cell("H2"));
            t.Row(r => r.Cell("a").Cell("b"));
        });
        GeneratedTemplate template = BuilderHarness.Build(definition, format);
        BuilderHarness.AssertInvariants(definition, template);

        if (format == TemplateFormat.Docx)
        {
            List<XElement> header = Docx(template).Descendants(_w + "tr").First().Elements(_w + "tc").ToList();
            Assert.Equal("C00000", header[0].Descendants(_w + "bottom").Single().Attribute(_w + "color")!.Value);
            Assert.Equal("808080", header[1].Descendants(_w + "bottom").Single().Attribute(_w + "color")!.Value);
        }
        else
        {
            List<List<XElement>> cells = OdtCells(template);
            Assert.Equal("2pt solid #c00000", cells[0][0].Attribute(_fo + "border-bottom")!.Value);
            Assert.Equal("0.5pt solid #808080", cells[0][1].Attribute(_fo + "border-bottom")!.Value);
        }
    }

    [Fact]
    public void CellBorder_InRowLoop_IsKeptOnClones()
    {
        TestDefinition definition = new TestDefinition(t => t.Content(c => c.Table(tb =>
        {
            tb.Columns(cols => cols.Relative(1));
            tb.ForEachRow(t.Data["items"], "item", (item, rows) => rows.Row(r => r.Cell(cell => cell.Border(Sides.Left, 0.75.Pt(), _line).Paragraph(item.Self))));
        })));
        (_, byte[] filled) = BuilderHarness.BuildAndFill(definition, TemplateFormat.Docx, """{ "items": [ "one", "two", "three" ] }""");
        List<XElement> cells = BuilderHarness.ReadXml(filled, "word/document.xml").Descendants(_w + "tc").ToList();
        Assert.Equal(3, cells.Count);
        Assert.All(cells, cell => Assert.Equal("single", Val(cell.Element(_w + "tcPr")!.Element(_w + "tcBorders")!, "left")));
    }

    [Theory]
    [InlineData("\"0.75pt #1F3864\"", "\"outerBorder\": \"0.75pt #1F3864\"")]
    [InlineData("{ \"top\": \"0.75pt #1F3864\", \"bottom\": \"0.5pt #D0D0D0\" }", "\"bottom\": \"0.5pt #D0D0D0\"")]
    public void Json_Borders_RoundTrip(string outer, string expected)
    {
        string json = $$"""
            {
              "templifyDefinition": 1,
              "identity": { "id": "borders", "version": 1 },
              "styles": { "table": { "Marked": { "outerBorder": {{outer}} } } },
              "content": [
                { "style": "Marked", "columns": [ 1, 1 ], "table": [ { "row": [ { "border": { "left": "0.75pt #1F3864" }, "content": "a" }, { "border": "1pt #C00000", "content": "b" } ] } ] }
              ]
            }
            """;
        ITemplateDefinition imported = Json.TemplateJson.Import(json);
        foreach (TemplateFormat format in BuilderHarness.Formats)
        {
            GeneratedTemplate template = BuilderHarness.Build(imported, format);
            BuilderHarness.AssertInvariants(imported, template);
        }

        string exported = Json.TemplateJson.Export(imported, BuilderHarness.Options(TemplateFormat.Docx)).Json;
        Assert.Contains(expected, exported, StringComparison.Ordinal);
        Assert.Contains("\"border\": \"1pt #C00000\"", exported, StringComparison.Ordinal);
        Assert.Contains("\"left\": \"0.75pt #1F3864\"", exported, StringComparison.Ordinal);
    }

    [Fact]
    public void Sides_None_Throws()
    {
        Assert.Throws<ArgumentException>(() => BuilderHarness.Build(Define(s => s.OuterBorder(Sides.None, 1.Pt(), _line), t => ThreeByTwo(t)), TemplateFormat.Docx));
        Assert.Throws<ArgumentException>(() => BuilderHarness.Build(Define(s => { }, t => ThreeByTwo(t, c => c.Border(Sides.None, 1.Pt(), _line))), TemplateFormat.Docx));
    }

    [Theory]
    [MemberData(nameof(Formats))]
    [Trait("Category", "LibreOffice")]
    public void LibreOffice_CellBorderIsDrawn(TemplateFormat format)
    {
        TestDefinition definition = new TestDefinition(t => t.Content(c => c.Table(tb =>
        {
            tb.Columns(cols => cols.Fixed(60.Mm()).Relative(1));
            tb.Row(r => r.Cell("Left").Cell(cell => cell.Border(Sides.Left, 1.5.Pt(), Color.FromHex("000000")).Paragraph("Right")));
        })));
        byte[] pdf = PdfLayout.Pdf(definition, format);
        PdfLayout.Ink ink = PdfLayout.Pixels(pdf);
        double row = PdfLayout.Words(pdf).Find("Right").YMin;

        // The line is at the second cell's left edge: frame start (25 mm) + 60 mm = 85 mm = 240.9 pt.
        int x = ink.Pixel(240.9);
        bool drawn = Enumerable.Range(x - ink.Pixel(1.5), ink.Pixel(3)).Any(px => ink.IsInk(px, ink.Pixel(row + 3)));
        Assert.True(drawn, "no vertical line at the second cell's left edge");
    }

    private static XDocument Docx(GeneratedTemplate template) => BuilderHarness.ReadXml(template.Content.ToArray(), "word/document.xml");

    private static string Val(XElement borders, string side) => borders.Element(_w + side)!.Attribute(_w + "val")!.Value;

    /// <summary>The cell properties of the body table, by row.</summary>
    private static List<List<XElement>> OdtCells(GeneratedTemplate template)
    {
        XDocument content = BuilderHarness.ReadXml(template.Content.ToArray(), "content.xml");
        XElement Properties(XElement cell)
        {
            string name = cell.Attribute(_table + "style-name")!.Value;
            return content.Descendants(_style + "style").Single(s => s.Attribute(_style + "name")!.Value == name).Element(_style + "table-cell-properties")!;
        }

        return content.Descendants(_table + "table-row").Select(r => r.Elements(_table + "table-cell").Select(Properties).ToList()).ToList();
    }
}
