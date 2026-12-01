// Copyright (c) 2026 TriasDev GmbH & Co. KG
// Licensed under the MIT License. See LICENSE file in the project root for full license information.

namespace TriasDev.Templify.Builder.Tests;

/// <summary>Findings of the final review before the merge into main (2026-12-01).</summary>
public sealed class ReviewFixesFinalTests
{
    private static readonly TemplatePath _total = TemplatePath.Root("total");

    [Theory]
    [InlineData(19.99, "total > 19.99")]
    [InlineData(0.1, "total > 0.1")]
    [InlineData(-2.5, "total > -2.5")]
    [InlineData(1234567.125, "total > 1234567.125")]
    [InlineData(1e20, "total > 100000000000000000000")]
    [InlineData(0.0000001, "total > 0.0000001")]
    [InlineData(3, "total > 3")]
    public void NumberInACondition_IsItsShortestDecimalText(double value, string expected)
    {
        // .NET 11 converts double to decimal exactly (19.99 → 19.989999999999998436805981328), .NET 10 rounded: the
        // condition text, and so the template's bytes and the exported JSON, differed by runtime.
        Assert.Equal(expected, _total.Gt(value).ToString());
    }
}

/// <summary>Final review I1: ODT table edges when a row loop or row conditional is the first or last row.</summary>
public sealed class OdtTableEdgeTests
{
    private static readonly System.Xml.Linq.XNamespace _table = "urn:oasis:names:tc:opendocument:xmlns:table:1.0";
    private static readonly System.Xml.Linq.XNamespace _style = "urn:oasis:names:tc:opendocument:xmlns:style:1.0";
    private static readonly System.Xml.Linq.XNamespace _fo = "urn:oasis:names:tc:opendocument:xmlns:xsl-fo-compatible:1.0";
    private static readonly TableStyleKey _boxed = new TableStyleKey("Boxed");

    public static TheoryData<Core.TemplateFormat> Formats => new TheoryData<Core.TemplateFormat>(BuilderHarness.Formats);

    public static TheoryData<string> Shapes => new TheoryData<string>("loop only", "header and loop", "last row conditional", "first row conditional");

    private static TestDefinition Define(string shape) => new TestDefinition(t =>
    {
        t.Styles(StyleSheet.Create(s => s.Table(_boxed, g => g.OuterBorder(3.Pt(), Color.FromHex("000000")).RowRule(0.25.Pt(), Color.FromHex("BBBBBB")))));
        t.Content(c => c.Table(tb =>
        {
            tb.Style(_boxed);
            tb.Columns(cols => cols.Relative(1));
            if (shape == "first row conditional")
            {
                tb.RowsIf(t.Data["show"], rows => rows.Row(r => r.Cell("shown")));
            }

            if (shape == "header and loop")
            {
                tb.HeaderRow(r => r.Cell("Head"));
            }

            if (shape is "loop only" or "header and loop")
            {
                tb.ForEachRow(t.Data["lines"], "line", (line, rows) => rows.Row(r => r.Cell(line.Self)));
            }
            else
            {
                tb.Row(r => r.Cell("a"));
                tb.Row(r => r.Cell("b"));
            }

            if (shape == "last row conditional")
            {
                tb.RowsIf(t.Data["show"], rows => rows.Row(r => r.Cell("shown")));
            }
        }));
    });

    private const string Data = """{ "lines": [ "one", "two", "three", "four" ], "show": false }""";

    [Fact]
    public void LoopRows_CarryOnlyRowRules_AndAnEdgeRowCarriesTheOuterLine()
    {
        GeneratedTemplate template = BuilderHarness.Build(Define("loop only"), Core.TemplateFormat.Odt);
        System.Xml.Linq.XDocument content = BuilderHarness.ReadXml(template.Content.ToArray(), "content.xml");
        string Style(System.Xml.Linq.XElement cell, string side) => content.Descendants(_style + "style")
            .Single(s => s.Attribute(_style + "name")!.Value == cell.Attribute(_table + "style-name")!.Value)
            .Element(_style + "table-cell-properties")!.Attribute(_fo + "border-" + side)!.Value;

        List<System.Xml.Linq.XElement> rows = content.Descendants(_table + "table").Single().Elements(_table + "table-row").ToList();
        System.Xml.Linq.XElement loopRow = rows.Single(r => OdtText(r) == "{{line}}");
        Assert.StartsWith("0.25pt", Style(loopRow.Element(_table + "table-cell")!, "top"), StringComparison.Ordinal);
        Assert.StartsWith("0.25pt", Style(loopRow.Element(_table + "table-cell")!, "bottom"), StringComparison.Ordinal);
        Assert.StartsWith("3pt", Style(rows[0].Element(_table + "table-cell")!, "bottom"), StringComparison.Ordinal);
        Assert.StartsWith("3pt", Style(rows[^1].Element(_table + "table-cell")!, "top"), StringComparison.Ordinal);
    }

    [Fact]
    public void PlainEdges_AddNoRow()
    {
        TestDefinition definition = new TestDefinition(t =>
        {
            t.Styles(StyleSheet.Create(s => s.Table(_boxed, g => g.OuterBorder(3.Pt(), Color.FromHex("000000")))));
            t.Content(c => c.Table(tb =>
            {
                tb.Style(_boxed);
                tb.Columns(cols => cols.Relative(1));
                tb.Row(r => r.Cell("a"));
                tb.Row(r => r.Cell("b"));
            }));
        });
        System.Xml.Linq.XDocument content = BuilderHarness.ReadXml(BuilderHarness.Build(definition, Core.TemplateFormat.Odt).Content.ToArray(), "content.xml");
        Assert.Equal(2, content.Descendants(_table + "table-row").Count());
    }

    [Theory]
    [MemberData(nameof(Shapes))]
    public void Edges_AreValidAndFill(string shape)
    {
        foreach (Core.TemplateFormat format in BuilderHarness.Formats)
        {
            BuilderHarness.BuildAndFill(Define(shape), format, Data);
        }
    }

    [Theory]
    [MemberData(nameof(Shapes))]
    [Trait("Category", "LibreOffice")]
    public void LibreOffice_OnlyTheTwoOuterLinesAreThick(string shape)
    {
        foreach (Core.TemplateFormat format in BuilderHarness.Formats)
        {
            PdfLayout.Ink ink = PdfLayout.Pixels(PdfLayout.Pdf(Define(shape), format, Data));

            // A column 3 pt inside the table's left edge (25 mm frame start): past the outer vertical line, before the
            // cell text (5.4 pt padding); only the horizontal lines cross it.
            int x = ink.Pixel((25 * 72 / 25.4) + 3);
            List<double> lines = ink.ColumnRuns(x).Select(r => ink.Points(r.Last - r.First + 1)).ToList();
            Assert.True(lines.Count(l => l >= 2) == 2, $"{format} {shape}: thick lines {string.Join(", ", lines.Select(l => l.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)))}");
        }
    }

    private static string OdtText(System.Xml.Linq.XElement element) => string.Concat(element.Descendants().Where(e => e.Name.LocalName == "p").Select(e => e.Value));
}

/// <summary>A path interpolated into literal text is reported, not printed as its name (API review I2).</summary>
public sealed class InterpolatedPathTests
{
    [Fact]
    public void InterpolatedPath_InLiteralText_IsTB1002()
    {
        TestDefinition definition = new TestDefinition(t =>
        {
            TemplatePath number = t.Data["report"]["number"];
            t.Content(c => c.Paragraph($"Report {number}"));
        });

        TemplateBuildException exception = Assert.Throws<TemplateBuildException>(
            () => TemplateBuilder.Build(definition, BuilderHarness.Options(Core.TemplateFormat.Docx)));

        BuildDiagnostic error = Assert.Single(exception.Errors);
        Assert.Equal("TB1002", error.Code);
        Assert.Contains("Report {{report.number}}", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void InterpolatedTypedPath_InLiteralText_IsTB1002()
    {
        TestDefinition definition = new TestDefinition(t =>
        {
            TemplatePath<string> number = t.DataAs<TypedPathTests.OrderData>().Path(o => o.Order.Number);
            t.Content(c => c.Paragraph(x => x.Text($"Order {number}")));
        });

        TemplateBuildException exception = Assert.Throws<TemplateBuildException>(
            () => TemplateBuilder.Build(definition, BuilderHarness.Options(Core.TemplateFormat.Docx)));

        Assert.Equal("TB1002", Assert.Single(exception.Errors).Code);
    }

    [Fact]
    public void PathToString_IsStillTheDottedPath()
    {
        TemplatePath number = TemplatePath.Root("report")["number"];

        Assert.Equal("report.number", number.ToString());
    }
}
