// Copyright (c) 2026 TriasDev GmbH & Co. KG
// Licensed under the MIT License. See LICENSE file in the project root for full license information.

using System.Text.Json.Nodes;
using TriasDev.Templify.Builder.Json;
using TriasDev.Templify.Builder.Sample;
using TriasDev.Templify.Core;

namespace TriasDev.Templify.Builder.Tests;

/// <summary>#274: an agent changes a definition in small steps (JSON Patch) and gets the check of the result.</summary>
public sealed class JsonPatchTests
{
    private static readonly TemplateBuildOptions _build = BuilderHarness.Options(TemplateFormat.Docx, "en-GB", SampleTexts.Catalog);

    private static TemplateJsonDocument Export() => TemplateJson.Export(new OrderConfirmation(BrandTheme.CreateDefault()), _build, SampleRunner.Components);

    private static TemplateJsonImportOptions Import(TemplateJsonDocument document) => new TemplateJsonImportOptions
    {
        Assets = document.Assets,
        Components = SampleRunner.Components,
        Shared = [BrandTheme.CreateDefault()],
        Data = DataCatalog.From<OrderData>(),
        AllowRawXml = true,
    };

    private static TemplatePatchResult Patch(string patch)
    {
        TemplateJsonDocument document = Export();
        return TemplateJson.Patch(document.Json, patch, Import(document), _build);
    }

    private static int SectionIndex(string json, string name) =>
        TemplateJson.Outline(json).Where(n => n.Depth == 0 && n.Pointer.StartsWith("/content/", StringComparison.Ordinal)).ToList().FindIndex(n => n.Kind == "section" && n.Label == name);

    [Fact]
    public void Add_AppendsABlock()
    {
        TemplatePatchResult result = Patch("""[ { "op": "add", "path": "/content/-", "value": "Thank you for your order." } ]""");
        Assert.True(result.Applied);
        Assert.Equal(TemplateCheckStatus.Ok, result.Check.Status);
        Assert.Equal("Thank you for your order.", (string?)JsonNode.Parse(result.Json)!["content"]!.AsArray()[^1]);
    }

    [Fact]
    public void Remove_ASection()
    {
        string json = Export().Json;
        int notes = SectionIndex(json, "notes");
        TemplatePatchResult result = Patch($$"""[ { "op": "remove", "path": "/content/{{notes}}" } ]""");
        Assert.Equal(TemplateCheckStatus.Ok, result.Check.Status);
        Assert.Equal(-1, SectionIndex(result.Json, "notes"));
    }

    [Fact]
    public void Replace_AParagraph()
    {
        TemplatePatchResult result = Patch("""[ { "op": "replace", "path": "/content/0/paragraph", "value": "Confirmation {{order.number}}" } ]""");
        Assert.Equal(TemplateCheckStatus.Ok, result.Check.Status);
        Assert.Equal("Confirmation {{order.number}}", (string?)JsonNode.Parse(result.Json)!["content"]![0]!["paragraph"]);
    }

    [Fact]
    public void Move_ASection()
    {
        string json = Export().Json;
        int notes = SectionIndex(json, "notes");
        int customer = SectionIndex(json, "customer");
        TemplatePatchResult result = Patch($$"""[ { "op": "move", "from": "/content/{{notes}}", "path": "/content/{{customer}}" } ]""");
        Assert.Equal(TemplateCheckStatus.Ok, result.Check.Status);
        Assert.Equal(customer, SectionIndex(result.Json, "notes"));
        Assert.Equal(customer + 1, SectionIndex(result.Json, "customer"));
    }

    [Fact]
    public void Copy_ABlock()
    {
        TemplatePatchResult result = Patch("""[ { "op": "copy", "from": "/content/0", "path": "/content/-" } ]""");
        JsonArray content = JsonNode.Parse(result.Json)!["content"]!.AsArray();
        Assert.True(JsonNode.DeepEquals(content[0], content[^1]));
        Assert.Equal(TemplateCheckStatus.Ok, result.Check.Status);
    }

    [Fact]
    public void Test_GuardsTheEdit()
    {
        string json = Export().Json;
        int customer = SectionIndex(json, "customer");
        Assert.True(Patch($$"""[ { "op": "test", "path": "/content/{{customer}}/section", "value": "customer" }, { "op": "remove", "path": "/content/{{customer}}" } ]""").Applied);

        TemplatePatchResult failed = Patch($$"""[ { "op": "test", "path": "/content/{{customer}}/section", "value": "items" }, { "op": "remove", "path": "/content/{{customer}}" } ]""");
        Assert.False(failed.Applied);
        Assert.Equal(("TB9207", "/0"), (failed.Check.Problems.Single().Code, failed.Check.Problems.Single().Location));
    }

    [Fact]
    public void FailingOp_LeavesTheInputUnchanged()
    {
        TemplateJsonDocument document = Export();
        TemplatePatchResult result = TemplateJson.Patch(
            document.Json,
            """[ { "op": "replace", "path": "/content/0/paragraph", "value": "x" }, { "op": "remove", "path": "/content/99" }, { "op": "add", "path": "/content/-", "value": "y" } ]""",
            Import(document),
            _build);
        Assert.False(result.Applied);
        Assert.Equal(document.Json, result.Json);
        Assert.Equal(TemplateCheckStatus.Broken, result.Check.Status);
        TemplateCheckProblem problem = Assert.Single(result.Check.Problems);
        Assert.Equal(("TB9207", "/1"), (problem.Code, problem.Location));
        Assert.Contains("/content/99", problem.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void MoveIntoItsOwnChild_Fails()
    {
        string json = Export().Json;
        int customer = SectionIndex(json, "customer");
        Assert.False(Patch($$"""[ { "op": "move", "from": "/content/{{customer}}", "path": "/content/{{customer}}/blocks/0" } ]""").Applied);
    }

    [Theory]
    [InlineData("nope")]
    [InlineData("""{ "op": "remove", "path": "/content/0" }""")]
    [InlineData("""[ { "op": "rename", "path": "/content/0" } ]""")]
    [InlineData("""[ { "op": "add", "path": "/content/-" } ]""")]
    [InlineData("""[ { "op": "move", "path": "/content/0" } ]""")]
    public void MalformedPatch_Fails(string patch)
    {
        TemplatePatchResult result = Patch(patch);
        Assert.False(result.Applied);
        Assert.Equal("TB9207", result.Check.Problems.Single().Code);
    }

    [Fact]
    public void PatchedButBroken_ReportsTheProblemAtItsPointer()
    {
        TemplatePatchResult result = Patch("""[ { "op": "add", "path": "/content/-", "value": "Shipped to {{order.shipTo}}" } ]""");
        Assert.True(result.Applied);
        Assert.Equal(TemplateCheckStatus.Broken, result.Check.Status);
        TemplateCheckProblem problem = Assert.Single(result.Check.Problems);
        Assert.Equal("order.shipTo", problem.DataPath);
        Assert.StartsWith("/content/", problem.Location, StringComparison.Ordinal);
    }

    [Fact]
    public void WithoutDataCatalog_Throws()
    {
        TemplateJsonDocument document = Export();
        Assert.Throws<ArgumentException>(() => TemplateJson.Patch(document.Json, "[]", new TemplateJsonImportOptions(), _build));
    }
}
