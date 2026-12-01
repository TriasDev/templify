// Copyright (c) 2026 TriasDev GmbH & Co. KG
// Licensed under the MIT License. See LICENSE file in the project root for full license information.

using System.Text.Json.Nodes;
using TriasDev.Templify.Builder.Json;
using TriasDev.Templify.Core;

namespace TriasDev.Templify.Builder.Tests;

/// <summary>Findings of the final review of #274.</summary>
public sealed class ReviewFixes274Tests
{
    public static TheoryData<TemplateFormat> Formats => new TheoryData<TemplateFormat>(BuilderHarness.Formats);

    private static string Definition(string content, string extra = "") =>
        $$"""{ "templifyDefinition": 1, "identity": { "id": "x", "version": 1 }, {{extra}} "content": {{content}} }""";

    // ── 1: Preview and Patch report, they do not throw ──────────────────────

    public static TheoryData<string, string?> PreviewInputs => new TheoryData<string, string?>
    {
        { Definition("""[ "Hello" ]"""), "" },
        { Definition("""[ "Hello" ]"""), "   " },
        { Definition("""[ "a\u0001b" ]"""), null },
        { Definition("""[ "a\uD800b" ]"""), null },
        { Definition("""[ "x" ]""", """ "styles": { "paragraph": { "P": { "name": "N\u0001" } } }, """), null },
    };

    [Theory]
    [MemberData(nameof(PreviewInputs))]
    public void Preview_NeverThrows(string json, string? data)
    {
        foreach (TemplateFormat format in BuilderHarness.Formats)
        {
            TemplatePreview preview = TemplateJson.Preview(json, new TemplateJsonImportOptions(), BuilderHarness.Options(format), data);
            Assert.Equal(TemplateCheckStatus.Broken, preview.Check.Status);
            Assert.Null(preview.Document);
        }
    }

    [Fact]
    public void Patch_WithBuild_ReportsAnInvalidCharacter()
    {
        TemplatePatchResult result = TemplateJson.Patch(Definition("""[ "Hello" ]"""), """[ { "op": "add", "path": "/content/-", "value": "a\u0001b" } ]""",
            new TemplateJsonImportOptions { Data = DataCatalog.From<Sample.OrderData>() }, BuilderHarness.Options(TemplateFormat.Docx));
        Assert.True(result.Applied);
        Assert.Equal(TemplateCheckStatus.Broken, result.Check.Status);
    }

    // ── 2: Preview keeps the fill's warnings ─────────────────────────────────

    [Fact]
    public void Preview_MissingLoopCollection_IsAWarning()
    {
        TemplatePreview preview = TemplateJson.Preview(Definition("""[ { "forEach": "items", "as": "item", "body": [ "{{item}}" ] } ]"""),
            new TemplateJsonImportOptions(), BuilderHarness.Options(TemplateFormat.Docx), "{}");
        Assert.Equal(TemplateCheckStatus.Warning, preview.Check.Status);
        Assert.Contains(preview.Check.Problems, p => p.DataPath == "items");
    }

    // ── 3: Preview text has headers, footers, tabs and line breaks ──────────

    [Theory]
    [MemberData(nameof(Formats))]
    public void PreviewText_HasPartsTabsAndBreaks(TemplateFormat format)
    {
        string json = Definition(
            """[ "BODY\tTAB  two spaces\nline2" ]""",
            """ "page": { "header": [ "HEADERTEXT" ], "footer": [ "FOOTERTEXT" ] }, """);
        TemplatePreview preview = TemplateJson.Preview(json, new TemplateJsonImportOptions(), BuilderHarness.Options(format), "{}");
        Assert.Contains("BODY\tTAB  two spaces\nline2", preview.Text, StringComparison.Ordinal);
        Assert.Contains("HEADERTEXT", preview.Text, StringComparison.Ordinal);
        Assert.Contains("FOOTERTEXT", preview.Text, StringComparison.Ordinal);
    }

    // ── 4: Outline reads any JSON object without throwing ───────────────────

    [Theory]
    [InlineData("""[ { "section": 5, "blocks": [] } ]""")]
    [InlineData("""[ { "toc": "x" } ]""")]
    [InlineData("""[ { "toc": { "maxLevel": "x" } } ]""")]
    [InlineData("""[ { "rule": "x" } ]""")]
    [InlineData("""[ { "if": "a", "then": [], "elseIf": [ "x" ] } ]""")]
    [InlineData("""[ { "style": 5, "paragraph": "x" } ]""")]
    [InlineData("""[ { "forEach": 5, "as": 1, "body": [] } ]""")]
    [InlineData("""[ { "component": 5 } ]""")]
    [InlineData("""[ { "spacer": 5 } ]""")]
    [InlineData("""[ { "paragraph": [ { "text": 5 } ] } ]""")]
    [InlineData("""[ { "columns": [1], "table": [ { "row": [ { "span": "x", "content": [ "a" ] } ] }, 5, { "forEachRow": 1, "as": 2, "rows": [] } ] } ]""")]
    [InlineData("""[ { "style": "B", "list": [ 5, { "forEach": 1, "as": 2, "items": [] }, { "item": 3 } ] } ]""")]
    public void Outline_WrongTypes_DoNotThrow(string content) => TemplateJson.Outline(Definition(content));

    [Theory]
    [InlineData("[]")]
    [InlineData("5")]
    public void Outline_NotAnObject_IsAnArgumentError(string json) =>
        Assert.Throws<ArgumentException>(() => TemplateJson.Outline(json));

    // ── 5: required flags match the reader ───────────────────────────────────

    public static TheoryData<string> Constructs => new TheoryData<string>(JsonVocabulary.All.Select(c => c.Name));

    [Theory]
    [MemberData(nameof(Constructs))]
    public void RequiredKeys_MatchTheReader(string name)
    {
        // Every required key is in the example; dropping it fails the import, dropping an optional one does not.
        Construct construct = JsonVocabulary.All.Single(c => c.Name == name);
        JsonObject example = JsonNode.Parse(construct.Example)!.AsObject();
        foreach (VocabularyKey key in construct.Keys)
        {
            if (!example.ContainsKey(key.Name))
            {
                Assert.False(key.Required, $"{name}.{key.Name} is required but not in the example.");
                continue;
            }

            // A component's params are needed when it has parameters (the example's has), not for one without.
            if (name == "component" && key.Name == "params")
            {
                continue;
            }

            JsonObject without = example.DeepClone().AsObject();
            without.Remove(key.Name);
            string json = JsonVocabularyTests.Place(construct, without);
            bool accepted = Imports(json) && (!key.Required || Builds(json));
            Assert.True(accepted != key.Required, $"{name}.{key.Name}: required {key.Required}, but the definition is {(accepted ? "accepted" : "rejected")} without it.");
        }
    }

    /// <summary>A required key the build checks (a table's columns) is required too.</summary>
    private static bool Builds(string json)
    {
        try
        {
            TemplateBuilder.Build(TemplateJson.Import(json, JsonVocabularyTests.ImportOptions), BuilderHarness.Options(TemplateFormat.Docx));
            return true;
        }
        catch (TemplateBuildException)
        {
            return false;
        }
    }

    private static bool Imports(string json)
    {
        try
        {
            TemplateJson.Import(json, JsonVocabularyTests.ImportOptions);
            return true;
        }
        catch (TemplateBuildException)
        {
            return false;
        }
    }
}
