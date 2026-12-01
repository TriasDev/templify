// Copyright (c) 2026 TriasDev GmbH & Co. KG
// Licensed under the MIT License. See LICENSE file in the project root for full license information.

using System.Text.Json;
using System.Text.Json.Nodes;
using Json.Schema;
using TriasDev.Templify.Builder.Json;
using TriasDev.Templify.Builder.Sample;
using TriasDev.Templify.Core;

namespace TriasDev.Templify.Builder.Tests;

/// <summary>#274: the JSON Schema of the definition format accepts what the reader accepts and rejects unknown keys.</summary>
public sealed class JsonSchemaTests
{
    public static TheoryData<string> Constructs => new TheoryData<string>(JsonVocabulary.All.Select(c => c.Name));

    private static EvaluationResults Evaluate(string schema, string instance)
    {
        JsonSchema parsed = JsonSchema.FromText(schema);
        using JsonDocument document = JsonDocument.Parse(instance);
        return parsed.Evaluate(document.RootElement, new EvaluationOptions { OutputFormat = OutputFormat.List });
    }

    private static string Errors(EvaluationResults results) =>
        string.Join(Environment.NewLine, (results.Details ?? []).Where(d => d.Errors is { Count: > 0 }).SelectMany(d => d.Errors!.Select(e => $"{d.InstanceLocation}: {e.Value}")).Take(20));

    private static string SampleExport() =>
        TemplateJson.Export(new OrderConfirmation(BrandTheme.CreateDefault()), BuilderHarness.Options(TemplateFormat.Docx, "en-GB", SampleTexts.Catalog), SampleRunner.Components).Json;

    [Fact]
    public void Schema_AcceptsTheSampleExport()
    {
        EvaluationResults results = Evaluate(TemplateJson.Schema(SampleRunner.Components), SampleExport());
        Assert.True(results.IsValid, Errors(results));
    }

    [Theory]
    [MemberData(nameof(Constructs))]
    public void Schema_AcceptsEveryVocabularyExample(string name)
    {
        Construct construct = JsonVocabulary.All.Single(c => c.Name == name);
        EvaluationResults results = Evaluate(TemplateJson.Schema(SampleRunner.Components), JsonVocabularyTests.Place(construct, JsonNode.Parse(construct.Example)!));
        Assert.True(results.IsValid, Errors(results));
    }

    [Fact]
    public void Schema_RejectsAnUnknownKey()
    {
        JsonObject definition = JsonNode.Parse(SampleExport())!.AsObject();
        definition["content"]![0]!.AsObject()["colour"] = "red";
        Assert.False(Evaluate(TemplateJson.Schema(SampleRunner.Components), definition.ToJsonString()).IsValid);
    }

    [Fact]
    public void Schema_RejectsABadLength()
    {
        JsonObject definition = JsonNode.Parse(SampleExport())!.AsObject();
        definition["page"]!["margins"] = "25";
        Assert.False(Evaluate(TemplateJson.Schema(), definition.ToJsonString()).IsValid);
    }

    [Fact]
    public void Schema_RejectsAnUnknownComponent_WhenComponentsGiven()
    {
        JsonObject definition = JsonNode.Parse(SampleExport())!.AsObject();
        definition["content"]!.AsArray().Add(JsonNode.Parse("""{ "component": "nope" }"""));
        Assert.False(Evaluate(TemplateJson.Schema(SampleRunner.Components), definition.ToJsonString()).IsValid);
        Assert.True(Evaluate(TemplateJson.Schema(), definition.ToJsonString()).IsValid);
    }

    [Fact]
    public void Schema_ChecksComponentParameters_WhenComponentsGiven()
    {
        JsonObject definition = JsonNode.Parse(SampleExport())!.AsObject();
        definition["content"]!.AsArray().Add(JsonNode.Parse("""{ "component": "address", "params": { "adress": "order.customer.address" } }"""));
        Assert.False(Evaluate(TemplateJson.Schema(SampleRunner.Components), definition.ToJsonString()).IsValid);
    }

    [Fact]
    public void Schema_IsDeterministic() =>
        Assert.Equal(TemplateJson.Schema(SampleRunner.Components), TemplateJson.Schema(SampleRunner.Components));
}
