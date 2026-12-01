// Copyright (c) 2026 TriasDev GmbH & Co. KG
// Licensed under the MIT License. See LICENSE file in the project root for full license information.

using System.Xml.Linq;
using TriasDev.Templify.Core;

namespace TriasDev.Templify.Builder.Tests;

/// <summary>
/// #296 F13: the 1 pt "Template Spacer" paragraphs that keep containers well-formed once the markers are gone must not
/// stack: one after a table that a marker follows, and one at a cell's end only when the cell may otherwise end with a
/// table or be empty.
/// </summary>
public sealed class SpacerStackingTests
{
    private static readonly XNamespace _w = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
    private static readonly XNamespace _text = "urn:oasis:names:tc:opendocument:xmlns:text:1.0";
    private static readonly XNamespace _table = "urn:oasis:names:tc:opendocument:xmlns:table:1.0";
    private static readonly XNamespace _office = "urn:oasis:names:tc:opendocument:xmlns:office:1.0";
    private static readonly BoxStyleKey _panel = new BoxStyleKey("Panel");
    private const string Spacer = "TemplifySpacer";

    public static TheoryData<TemplateFormat> Formats => new TheoryData<TemplateFormat>(BuilderHarness.Formats);

    private static void Inner(BlockComposer c) => c.Table(t =>
    {
        t.Columns(cols => cols.Relative(1));
        t.Row(r => r.Cell("inner"));
    });

    private static TestDefinition Define(Action<TemplateComposer, BlockComposer> content) => new TestDefinition(t =>
    {
        t.Styles(StyleSheet.Create(s => s.Box(_panel, b => b.Border(1.Pt(), Color.FromHex("C0C0C0")))));
        t.Content(c => content(t, c));
    });

    [Theory]
    [MemberData(nameof(Formats))]
    public void BoxEndingWithConditional_HasOneSpacerAfterFilling(TemplateFormat format)
    {
        TestDefinition definition = Define((t, c) => c.Box(_panel, b =>
        {
            Inner(b);
            b.If(t.Data["show"], x => x.Paragraph("shown"));
        }));
        (_, byte[] filled) = BuilderHarness.BuildAndFill(definition, format, """{ "show": false }""");
        Assert.Equal(new[] { "table", Spacer }, OuterCell(format, filled));
    }

    [Theory]
    [MemberData(nameof(Formats))]
    public void PartEndingWithConditionalAfterTable_HasOneSpacer(TemplateFormat format)
    {
        TestDefinition definition = Define((t, c) =>
        {
            Inner(c);
            c.If(t.Data["show"], x => x.Paragraph("shown"));
        });
        (_, byte[] filled) = BuilderHarness.BuildAndFill(definition, format, """{ "show": false }""");
        Assert.Equal(1, Body(format, filled).Count(e => e == Spacer));
    }

    [Theory]
    [MemberData(nameof(Formats))]
    public void CellOnlyConditional_StillEndsWithAParagraph(TemplateFormat format)
    {
        TestDefinition definition = Define((t, c) => c.Box(_panel, b => b.If(t.Data["show"], x => x.Paragraph("shown"))));
        (_, byte[] filled) = BuilderHarness.BuildAndFill(definition, format, """{ "show": false }""");
        Assert.NotEmpty(OuterCell(format, filled));
        Assert.NotEqual("table", OuterCell(format, filled)[^1]);
    }

    [Theory]
    [MemberData(nameof(Formats))]
    public void CellEndingWithTable_StillGetsItsSpacer(TemplateFormat format)
    {
        TestDefinition definition = Define((t, c) => c.Box(_panel, b =>
        {
            b.Paragraph("first");
            Inner(b);
        }));
        GeneratedTemplate template = BuilderHarness.Build(definition, format);
        BuilderHarness.AssertInvariants(definition, template);
        Assert.Equal(new[] { "p", "table", Spacer }, OuterCell(format, template.Content.ToArray()));
    }

    [Theory]
    [MemberData(nameof(Formats))]
    [Trait("Category", "LibreOffice")]
    public void LibreOffice_BoxHeightDoesNotGrowBySpacers(TemplateFormat format)
    {
        double After(bool conditional)
        {
            TestDefinition definition = Define((t, c) =>
            {
                c.Paragraph("Before");
                c.Box(_panel, b =>
                {
                    Inner(b);
                    if (conditional)
                    {
                        b.If(t.Data["show"], x => x.Paragraph("shown"));
                    }
                });
                c.Paragraph("After");
            });
            List<PdfLayout.Word> words = PdfLayout.Words(PdfLayout.Pdf(definition, format, """{ "show": false }"""));
            return words.Find("After").YMin - words.Find("Before").YMin;
        }

        Assert.InRange(After(conditional: true) - After(conditional: false), -0.5, 0.5);
    }

    /// <summary>The outer box cell's children: "table", "p", or the spacer style for a spacer paragraph.</summary>
    private static List<string> OuterCell(TemplateFormat format, byte[] package)
    {
        XDocument document = BuilderHarness.ReadXml(package, BuilderHarness.MainPart(format));
        if (format == TemplateFormat.Docx)
        {
            XElement cell = document.Root!.Element(_w + "body")!.Element(_w + "tbl")!.Element(_w + "tr")!.Element(_w + "tc")!;
            return cell.Elements().Where(e => e.Name != _w + "tcPr").Select(e => e.Name == _w + "tbl" ? "table" : DocxStyle(e) ?? "p").ToList();
        }

        XElement odtCell = document.Descendants(_office + "text").First().Element(_table + "table")!.Descendants(_table + "table-cell").First();
        return odtCell.Elements().Select(e => e.Name == _table + "table" ? "table" : e.Attribute(_text + "style-name")?.Value == Spacer ? Spacer : "p").ToList();
    }

    /// <summary>The body's children: "table", "p", or the spacer style for a spacer paragraph.</summary>
    private static List<string> Body(TemplateFormat format, byte[] package)
    {
        XDocument document = BuilderHarness.ReadXml(package, BuilderHarness.MainPart(format));
        IEnumerable<XElement> children = format == TemplateFormat.Docx
            ? document.Root!.Element(_w + "body")!.Elements().Where(e => e.Name != _w + "sectPr")
            : document.Descendants(_office + "text").First().Elements().Where(e => e.Name == _text + "p" || e.Name == _table + "table");
        return children.Select(e => e.Name.LocalName is "tbl" or "table" ? "table"
            : (format == TemplateFormat.Docx ? DocxStyle(e) : e.Attribute(_text + "style-name")?.Value) == Spacer ? Spacer : "p").ToList();
    }

    private static string? DocxStyle(XElement paragraph) => paragraph.Element(_w + "pPr")?.Element(_w + "pStyle")?.Attribute(_w + "val")?.Value;
}
