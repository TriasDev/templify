// Copyright (c) 2026 TriasDev GmbH & Co. KG
// Licensed under the MIT License. See LICENSE file in the project root for full license information.

using TriasDev.Templify.Builder.Json;
using TriasDev.Templify.Builder.Sample;
using TriasDev.Templify.Core;

namespace TriasDev.Templify.Builder.Tests;

/// <summary>#274: an agent sees what a definition makes (Preview): the filled document and its text.</summary>
public sealed class JsonPreviewTests
{
    public static TheoryData<TemplateFormat> Formats => new TheoryData<TemplateFormat>(BuilderHarness.Formats);

    private static TemplateJsonDocument Export() =>
        TemplateJson.Export(new OrderConfirmation(BrandTheme.CreateDefault()), BuilderHarness.Options(TemplateFormat.Docx, "en-GB", SampleTexts.Catalog), SampleRunner.Components);

    private static TemplateJsonImportOptions Import(TemplateJsonDocument document) => new TemplateJsonImportOptions
    {
        Assets = document.Assets,
        Components = SampleRunner.Components,
        Shared = [BrandTheme.CreateDefault()],
        AllowRawXml = true,
    };

    [Theory]
    [MemberData(nameof(Formats))]
    public void Preview_FillsWithData(TemplateFormat format)
    {
        TemplateJsonDocument document = Export();
        TemplatePreview preview = TemplateJson.Preview(document.Json, Import(document), BuilderHarness.Options(format, "en-GB", SampleTexts.Catalog), SampleResources.SampleData);

        Assert.Equal(TemplateCheckStatus.Ok, preview.Check.Status);
        Assert.NotNull(preview.Document);
        BuilderHarness.AssertPackage(format, preview.Document!);
        Assert.Contains("Order confirmation", preview.Text, StringComparison.Ordinal);
        Assert.Contains("Example Trading GmbH", preview.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("{{", preview.Text, StringComparison.Ordinal);
    }

    [Fact]
    public void Preview_WithoutData_UsesTheWitness()
    {
        TemplateJsonDocument document = Export();
        TemplatePreview preview = TemplateJson.Preview(document.Json, Import(document), BuilderHarness.Options(TemplateFormat.Docx, "en-GB", SampleTexts.Catalog));
        Assert.Equal(TemplateCheckStatus.Ok, preview.Check.Status);
        Assert.NotNull(preview.Text);
        Assert.DoesNotContain("{{", preview.Text, StringComparison.Ordinal);
    }

    [Fact]
    public void Preview_BrokenDefinition_ReturnsProblems_NoDocument()
    {
        TemplateJsonDocument document = Export();
        string broken = TemplateJson.Patch(document.Json, """[ { "op": "replace", "path": "/content/0/style", "value": "Nope" } ]""",
            new TemplateJsonImportOptions { Data = DataCatalog.From<OrderData>() }).Json;
        TemplatePreview preview = TemplateJson.Preview(broken, Import(document), BuilderHarness.Options(TemplateFormat.Docx, "en-GB", SampleTexts.Catalog));
        Assert.Equal(TemplateCheckStatus.Broken, preview.Check.Status);
        Assert.Null(preview.Document);
        Assert.Null(preview.Text);
        Assert.Contains(preview.Check.Problems, p => p.Code == "TB2010");
    }

    [Fact]
    public void Preview_FillFailure_IsAProblem()
    {
        string json = """{ "templifyDefinition": 1, "identity": { "id": "x", "version": 1 }, "content": [ { "forEach": "items", "as": "item", "body": [ "{{item}}" ] } ] }""";
        TemplatePreview preview = TemplateJson.Preview(json, new TemplateJsonImportOptions(), BuilderHarness.Options(TemplateFormat.Docx), """{ "items": "not a list" }""");
        Assert.Equal(TemplateCheckStatus.Broken, preview.Check.Status);
        Assert.Null(preview.Document);
        Assert.Contains(preview.Check.Problems, p => p.Code == "TB9302");
    }

    [Fact]
    public void Preview_MissingValue_IsAWarning()
    {
        string json = """{ "templifyDefinition": 1, "identity": { "id": "x", "version": 1 }, "content": [ "Hello {{name}} {{surname}}" ] }""";
        TemplatePreview preview = TemplateJson.Preview(json, new TemplateJsonImportOptions(), BuilderHarness.Options(TemplateFormat.Odt), """{ "name": "Ada" }""");
        Assert.Equal(TemplateCheckStatus.Warning, preview.Check.Status);
        Assert.Equal("surname", Assert.Single(preview.Check.Problems).DataPath);
        Assert.Contains("Hello Ada", preview.Text, StringComparison.Ordinal);
    }

    [Fact]
    public void Preview_BadDataJson_IsAProblem()
    {
        string json = """{ "templifyDefinition": 1, "identity": { "id": "x", "version": 1 }, "content": [ "Hello" ] }""";
        TemplatePreview preview = TemplateJson.Preview(json, new TemplateJsonImportOptions(), BuilderHarness.Options(TemplateFormat.Docx), "{ nope");
        Assert.Equal(TemplateCheckStatus.Broken, preview.Check.Status);
        Assert.Null(preview.Document);
    }
}
