// Copyright (c) 2026 TriasDev GmbH & Co. KG
// Licensed under the MIT License. See LICENSE file in the project root for full license information.

using System.Text.Json.Nodes;
using TriasDev.Templify.Builder.Json;
using TriasDev.Templify.Builder.Sample;
using TriasDev.Templify.Core;

namespace TriasDev.Templify.Builder.Tests;

/// <summary>#274: an agent finds its way around a definition (Outline) and reads one part of it (Read).</summary>
public sealed class JsonOutlineTests
{
    private static string Sample() =>
        TemplateJson.Export(new OrderConfirmation(BrandTheme.CreateDefault()), BuilderHarness.Options(TemplateFormat.Docx, "en-GB", SampleTexts.Catalog), SampleRunner.Components).Json;

    [Fact]
    public void Outline_ListsBlocksWithPointersKindsAndLabels()
    {
        IReadOnlyList<TemplateJsonNode> outline = TemplateJson.Outline(Sample());

        Assert.Contains(outline, n => n.Pointer == "/content/0" && n.Kind == "paragraph" && n.Label == "DocTitle: [[title]]" && n.Depth == 0);
        Assert.Contains(outline, n => n.Pointer == "/content/3" && n.Kind == "section" && n.Label == "customer" && n.Depth == 0);
        Assert.Contains(outline, n => n.Pointer == "/content/3/blocks/0" && n.Kind == "paragraph" && n.Label == "SectionHeading: [[customer]]" && n.Depth == 1);
        Assert.Contains(outline, n => n.Pointer == "/content/3/blocks/2" && n.Kind == "if" && n.Label == "order.customer.contact is not empty" && n.Depth == 1);
        Assert.Contains(outline, n => n.Pointer == "/content/3/blocks/3" && n.Kind == "component" && n.Label == "address" && n.Depth == 1);
        Assert.Contains(outline, n => n.Pointer == "/content/4/blocks/1" && n.Kind == "table");
        Assert.Contains(outline, n => n.Pointer == "/content/4/blocks/1/table/1" && n.Kind == "forEachRow" && n.Label == "order.lines as line" && n.Depth == 2);
        Assert.Contains(outline, n => n.Pointer == "/content/5/blocks/0/elseIf/0" && n.Kind == "elseIf" && n.Label == "order.status in (\"overdue\", \"reminded\")");
        Assert.Contains(outline, n => n.Pointer == "/content/5/blocks/0/else/0" && n.Kind == "paragraph");
        Assert.Contains(outline, n => n.Pointer == "/page/footer/0" && n.Kind == "paragraph");
        Assert.Contains(outline, n => n.Pointer == "/content/6/blocks/0/then/1/list/0" && n.Kind == "forEach");

        // Document order: a parent comes before its children.
        Assert.True(outline.ToList().FindIndex(n => n.Pointer == "/content/3") < outline.ToList().FindIndex(n => n.Pointer == "/content/3/blocks/0"));
    }

    [Fact]
    public void Outline_RowLabelStartsWithTheColumnsItCovers()
    {
        // The agent trial: adding a column means every row must cover one more; spans count.
        IReadOnlyList<TemplateJsonNode> rows = TemplateJson.Outline(Sample()).Where(n => n.Kind is "row" or "headerRow").ToList();
        Assert.NotEmpty(rows);
        Assert.All(rows.Where(r => r.Pointer.StartsWith("/content/4/blocks/1/", StringComparison.Ordinal)), r => Assert.StartsWith("4 columns: ", r.Label, StringComparison.Ordinal));
    }

    [Fact]
    public void Outline_LongTextIsShortened()
    {
        string json = """{ "templifyDefinition": 1, "identity": { "id": "x", "version": 1 }, "content": [ "This paragraph is much longer than forty characters, so it is cut." ] }""";
        TemplateJsonNode node = Assert.Single(TemplateJson.Outline(json));
        Assert.Equal("This paragraph is much longer than forty…", node.Label);
    }

    [Fact]
    public void Read_ReturnsTheSubtree()
    {
        JsonNode part = JsonNode.Parse(TemplateJson.Read(Sample(), "/content/3/blocks/3"))!;
        Assert.Equal("address", (string?)part["component"]);
        Assert.Equal("order.customer.address", (string?)part["params"]!["address"]);
    }

    [Fact]
    public void Read_EscapedPointer()
    {
        string json = """{ "templifyDefinition": 1, "identity": { "id": "x", "version": 1 }, "texts": { "a/b": { "en": "slash" }, "c~d": { "en": "tilde" } }, "content": [] }""";
        Assert.Contains("slash", TemplateJson.Read(json, "/texts/a~1b"), StringComparison.Ordinal);
        Assert.Contains("tilde", TemplateJson.Read(json, "/texts/c~0d"), StringComparison.Ordinal);
    }

    [Fact]
    public void Read_Root() => Assert.Contains("templifyDefinition", TemplateJson.Read(Sample(), string.Empty), StringComparison.Ordinal);

    [Theory]
    [InlineData("/content/99")]
    [InlineData("/nothing")]
    [InlineData("content/0")]
    [InlineData("/content/01")]
    [InlineData("/content/-")]
    [InlineData("/content/0/paragraph/x")]
    public void Read_MissingOrMalformed_Throws(string pointer) =>
        Assert.Throws<ArgumentException>(() => TemplateJson.Read(Sample(), pointer));
}
