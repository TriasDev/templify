// Copyright (c) 2026 TriasDev GmbH & Co. KG
// Licensed under the MIT License. See LICENSE file in the project root for full license information.

using System.Xml.Linq;
using TriasDev.Templify.Core;

namespace TriasDev.Templify.Builder.Tests;

/// <summary>#295 F9: the look of a table of contents' entries, a paragraph style per level.</summary>
public sealed class TocEntryStyleTests
{
    private static readonly XNamespace _w = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
    private static readonly XNamespace _text = "urn:oasis:names:tc:opendocument:xmlns:text:1.0";

    private static readonly ParagraphStyleKey _body = new ParagraphStyleKey("Body", "Body Copy");
    private static readonly ParagraphStyleKey _heading = new ParagraphStyleKey("Heading", "Section Heading");
    private static readonly ParagraphStyleKey _tocPart = new ParagraphStyleKey("TocPart", "Contents Part");
    private static readonly ParagraphStyleKey _tocSection = new ParagraphStyleKey("TocSection", "Contents Section");

    public static TheoryData<TemplateFormat> Formats => new TheoryData<TemplateFormat>(BuilderHarness.Formats);

    private static TestDefinition Define(Action<BlockComposer> content) => new TestDefinition(t =>
    {
        t.Styles(StyleSheet.Create(s =>
        {
            s.Paragraph(_body, p => p.Size(10.Pt()));
            s.Paragraph(_heading, p => p.BasedOn(_body).Bold().OutlineLevel(1));
            s.Paragraph(_tocPart, p => p.BasedOn(_body).Bold().SpaceBefore(6.Pt()));
            s.Paragraph(_tocSection, p => p.BasedOn(_body).IndentStart(5.Mm()));
        }));
        t.Content(content);
    });

    private static TestDefinition Styled() => Define(c => c
        .TableOfContents(3, toc => toc.Level(1, _tocPart).Level(2, _tocSection))
        .Paragraph(_heading, "Introduction")
        .Paragraph(_body, "Text"));

    [Fact]
    public void Docx_DefinesTocStylesBasedOnTheEntryStyles()
    {
        GeneratedTemplate template = BuilderHarness.Build(Styled(), TemplateFormat.Docx);
        BuilderHarness.AssertInvariants(Styled(), template);
        List<XElement> styles = BuilderHarness.ReadXml(template.Content.ToArray(), "word/styles.xml").Descendants(_w + "style").ToList();

        XElement toc1 = styles.Single(s => s.Attribute(_w + "styleId")?.Value == "TOC1");
        Assert.Equal(("toc 1", "TocPart"), (toc1.Element(_w + "name")!.Attribute(_w + "val")!.Value, toc1.Element(_w + "basedOn")!.Attribute(_w + "val")!.Value));
        Assert.Equal("TocSection", styles.Single(s => s.Attribute(_w + "styleId")?.Value == "TOC2").Element(_w + "basedOn")!.Attribute(_w + "val")!.Value);
        Assert.DoesNotContain(styles, s => s.Attribute(_w + "styleId")?.Value == "TOC3");
    }

    [Fact]
    public void Odt_EntryTemplatesUseTheEntryStyles()
    {
        GeneratedTemplate template = BuilderHarness.Build(Styled(), TemplateFormat.Odt);
        BuilderHarness.AssertInvariants(Styled(), template);
        List<string?> styles = BuilderHarness.ReadXml(template.Content.ToArray(), "content.xml").Descendants(_text + "table-of-content-entry-template")
            .Select(e => e.Attribute(_text + "style-name")?.Value).ToList();
        Assert.Equal(new[] { "TocPart", "TocSection", "Contents_20_3" }, styles);
    }

    [Theory]
    [MemberData(nameof(Formats))]
    public void NoEntryStyles_BuildsAsBefore(TemplateFormat format) =>
        Assert.Equal(
            BuilderHarness.Build(Define(c => c.TableOfContents(3)), format).ContentHash,
            BuilderHarness.Build(Define(c => c.TableOfContents(3, toc => { })), format).ContentHash);

    [Fact]
    public void LevelOutsideTheTable_Throws() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => BuilderHarness.Build(Define(c => c.TableOfContents(2, toc => toc.Level(3, _tocPart))), TemplateFormat.Docx));

    [Theory]
    [InlineData("undefined", "TB2010")]
    [InlineData("heading", "TB8002")]
    [InlineData("conflict", "TB8003")]
    public void EntryStyleProblems_AreBuildErrors(string kind, string code)
    {
        TestDefinition definition = Define(c =>
        {
            switch (kind)
            {
                case "undefined":
                    c.TableOfContents(2, toc => toc.Level(1, new ParagraphStyleKey("Missing", "Missing")));
                    break;
                case "heading":
                    c.TableOfContents(2, toc => toc.Level(1, _heading));
                    break;
                default:
                    c.TableOfContents(2, toc => toc.Level(1, _tocPart)).TableOfContents(2, toc => toc.Level(1, _tocSection));
                    break;
            }
        });
        TemplateBuildException error = Assert.Throws<TemplateBuildException>(() => BuilderHarness.Build(definition, TemplateFormat.Docx));
        Assert.Contains(error.Errors, e => e.Code == code);
    }

    [Theory]
    [InlineData("TOC1", "My Toc", "TB2001")]
    [InlineData("toc1", "My Toc", "TB2001")]
    [InlineData("Mine", "toc 1", "TB2002")]
    [InlineData("Other", "TOC 1", "TB2002")]
    public void UserStyleTakingAGeneratedTocName_IsAnError(string id, string name, string code)
    {
        // DOCX writes "toc 1" (id TOC1) for a styled level 1: a user style with that id or name would be a duplicate.
        TestDefinition definition = new TestDefinition(t =>
        {
            t.Styles(StyleSheet.Create(s =>
            {
                s.Paragraph(_body, p => p.Size(10.Pt()));
                s.Paragraph(_tocPart, p => p.BasedOn(_body).Bold());
                s.Paragraph(new ParagraphStyleKey(id, name), p => p.BasedOn(_body));
            }));
            t.Content(c => c.TableOfContents(2, toc => toc.Level(1, _tocPart)));
        });
        TemplateBuildException error = Assert.Throws<TemplateBuildException>(() => BuilderHarness.Build(definition, TemplateFormat.Docx));
        Assert.Contains(error.Errors, e => e.Code == code);
    }

    [Fact]
    public void UserStyleNamedLikeTocWithoutEntryStyles_StillBuilds() =>
        BuilderHarness.Build(new TestDefinition(t =>
        {
            t.Styles(StyleSheet.Create(s => s.Paragraph(new ParagraphStyleKey("TOC1", "toc 1"), p => p.Bold())));
            t.Content(c => c.TableOfContents(2));
        }), TemplateFormat.Docx);

    [Fact]
    public void Odt_UnstyledTableOfContents_UsesTheDocumentsEntryStyles()
    {
        // DOCX entry styles are document-wide, so an unstyled table of contents gets them too; the ODT says the same.
        TestDefinition definition = Define(c => c.TableOfContents(2, toc => toc.Level(1, _tocPart)).TableOfContents(2, toc => toc.Level(2, _tocSection)).TableOfContents(2));
        List<string?> styles = BuilderHarness.ReadXml(BuilderHarness.Build(definition, TemplateFormat.Odt).Content.ToArray(), "content.xml")
            .Descendants(_text + "table-of-content-entry-template").Select(e => e.Attribute(_text + "style-name")?.Value).ToList();
        Assert.Equal(new[] { "TocPart", "TocSection", "TocPart", "TocSection", "TocPart", "TocSection" }, styles);
    }

    [Theory]
    [InlineData("[]")]
    [InlineData("\"TocPart\"")]
    [InlineData("null")]
    public void Json_LevelsNotAnObject_IsAnError(string levels)
    {
        string json = $$"""
            {
              "templifyDefinition": 1,
              "identity": { "id": "toc", "version": 1 },
              "content": [ { "toc": { "maxLevel": 2, "levels": {{levels}} } } ]
            }
            """;
        TemplateBuildException error = Assert.Throws<TemplateBuildException>(() => Json.TemplateJson.Import(json));
        Assert.Contains(error.Errors, e => e.Location == "/content/0/toc/levels");
    }

    [Theory]
    [MemberData(nameof(Formats))]
    public void Json_EntryStyles_RoundTrip(TemplateFormat format)
    {
        const string json = """
            {
              "templifyDefinition": 1,
              "identity": { "id": "toc", "version": 1 },
              "styles": { "paragraph": {
                "Heading": { "name": "Section Heading", "outlineLevel": 1 },
                "TocPart": { "name": "Contents Part", "bold": true }
              } },
              "content": [ { "toc": { "maxLevel": 2, "levels": { "1": "TocPart" } } }, { "style": "Heading", "paragraph": "Intro" } ]
            }
            """;
        ITemplateDefinition imported = Json.TemplateJson.Import(json);
        GeneratedTemplate template = BuilderHarness.Build(imported, format);
        BuilderHarness.AssertInvariants(imported, template);
        Assert.Contains("\"levels\": {\"1\": \"TocPart\"}", Json.TemplateJson.Export(imported, BuilderHarness.Options(format)).Json, StringComparison.Ordinal);
    }
}
