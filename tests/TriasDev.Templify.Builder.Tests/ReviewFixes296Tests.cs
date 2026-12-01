// Copyright (c) 2026 TriasDev GmbH & Co. KG
// Licensed under the MIT License. See LICENSE file in the project root for full license information.

using TriasDev.Templify.Core;

namespace TriasDev.Templify.Builder.Tests;

/// <summary>Findings of the final review of #296.</summary>
public sealed class ReviewFixes296Tests
{
    public static TheoryData<TemplateFormat> Formats => new TheoryData<TemplateFormat>(BuilderHarness.Formats);

    [Theory]
    [MemberData(nameof(Formats))]
    public void NarrowGutterColumn_WithDefaultPadding_StillBuilds(TemplateFormat format)
    {
        // Before #296 a gutter column narrower than Word's default cell margins built; it must still.
        TestDefinition definition = new TestDefinition(t => t.Content(c => c.Table(tb =>
        {
            tb.Columns(cols => cols.Relative(1).Fixed(8.Pt()).Relative(1));
            tb.Row(r => r.Cell("left").Cell(string.Empty).Cell("right"));
        })));
        GeneratedTemplate template = BuilderHarness.Build(definition, format);
        BuilderHarness.AssertInvariants(definition, template);
    }

    [Fact]
    public void BorderBottomSpace_AboveWhatDocxHolds_Throws()
    {
        // DOCX holds a border space of 0 to 31 pt (ST_PointMeasure); more would be an invalid document.
        TestDefinition definition = new TestDefinition(t =>
        {
            t.Styles(StyleSheet.Create(s => s.Paragraph(new ParagraphStyleKey("Head", "Head"), p => p.BorderBottom(0.75.Pt(), Color.FromHex("C8C8C8"), 32.Pt()))));
            t.Content(c => c.Paragraph("x"));
        });
        Assert.Throws<ArgumentOutOfRangeException>(() => BuilderHarness.Build(definition, TemplateFormat.Docx));
    }

    [Theory]
    [MemberData(nameof(Formats))]
    public void ZeroIndent_BuildsLikeNoIndent(TemplateFormat format)
    {
        TestDefinition Define(bool indent) => new TestDefinition(t => t.Content(c => c.Table(tb =>
        {
            if (indent)
            {
                tb.Indent(Length.Zero);
            }

            tb.Columns(cols => cols.Relative(1));
            tb.Row(r => r.Cell("x"));
        })));
        Assert.Equal(BuilderHarness.Build(Define(indent: false), format).ContentHash, BuilderHarness.Build(Define(indent: true), format).ContentHash);
    }
}
