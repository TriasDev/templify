// Copyright (c) 2026 TriasDev GmbH & Co. KG
// Licensed under the MIT License. See LICENSE file in the project root for full license information.

using TriasDev.Templify.Core;
using TriasDev.Templify.Tests.Helpers;

namespace TriasDev.Templify.Tests.Core;

/// <summary>
/// #299: with data, validation resolves the whole path of a loop item (not only its first segment), for values and
/// condition variables, in DOCX and ODT. A path counts as present when any item has it; a null on the way is present.
/// </summary>
public sealed class LoopItemPathValidationTests
{
    public static TheoryData<string> Formats => new TheoryData<string>("docx", "odt");

    private static Dictionary<string, object> Data() => new Dictionary<string, object>
    {
        ["lines"] = new List<Dictionary<string, object?>>
        {
            new() { ["product"] = new Dictionary<string, object> { ["name"] = "p" }, ["note"] = null, ["tags"] = new List<string> { "t" } },
            new() { ["product"] = new Dictionary<string, object> { ["name"] = "q", ["sku"] = "s" } },
        },
        ["config"] = new Dictionary<string, object> { ["limit"] = 3 },
        ["json"] = System.Text.Json.JsonDocument.Parse("""{ "rows": [ { "cell": { "value": 1 } } ] }""").RootElement,
    };

    private static ValidationResult Validate(string format, params string[] paragraphs)
    {
        if (format == "docx")
        {
            DocumentBuilder docx = new DocumentBuilder();
            foreach (string paragraph in paragraphs)
            {
                docx.AddParagraph(paragraph);
            }

            using MemoryStream stream = docx.ToStream();
            return new DocumentTemplateProcessor().ValidateTemplate(stream, Data());
        }

        OdtDocumentBuilder odt = new OdtDocumentBuilder();
        foreach (string paragraph in paragraphs)
        {
            odt.AddParagraph(paragraph);
        }

        using MemoryStream odtStream = new MemoryStream(odt.ToBytes());
        return new OdtTemplateProcessor().ValidateTemplate(odtStream, Data());
    }

    [Theory]
    [MemberData(nameof(Formats))]
    public void NamedItem_MissingNestedValue_IsMissing(string format) =>
        Assert.Equal(new[] { "line.product.removed" }, Validate(format, "{{#foreach line in lines}}", "{{line.product.removed}}", "{{/foreach}}").MissingVariables);

    [Theory]
    [MemberData(nameof(Formats))]
    public void NamedItem_MissingNestedConditionVariable_IsWarned(string format)
    {
        // A missing condition variable is a warning (the condition is false), as for top-level paths.
        ValidationResult result = Validate(format, "{{#foreach line in lines}}", "{{#if line.product.removed}}", "x", "{{/if}}", "{{/foreach}}");
        Assert.Contains(result.Warnings, w => w.Type == ValidationWarningType.MissingConditionVariable && w.Message.Contains("line.product.removed", StringComparison.Ordinal));
    }

    [Theory]
    [MemberData(nameof(Formats))]
    public void ImplicitItem_MissingNestedValue_IsMissing(string format) =>
        Assert.Equal(new[] { "product.removed" }, Validate(format, "{{#foreach lines}}", "{{product.name}} {{product.removed}}", "{{/foreach}}").MissingVariables);

    [Theory]
    [MemberData(nameof(Formats))]
    public void PresentInAnyItem_IsPresent(string format)
    {
        ValidationResult result = Validate(format, "{{#foreach line in lines}}", "{{line.product.name}} {{line.product.sku}} {{line.tags[0]}}", "{{#if line.product.sku}}", "x", "{{/if}}", "{{/foreach}}");
        Assert.Empty(result.MissingVariables);
        Assert.DoesNotContain(result.Warnings, w => w.Type == ValidationWarningType.MissingConditionVariable);
        Assert.True(result.IsValid);
    }

    [Theory]
    [MemberData(nameof(Formats))]
    public void NullOnTheWay_IsPresent(string format) =>
        Assert.Empty(Validate(format, "{{#foreach line in lines}}", "{{line.note.text}}", "{{/foreach}}").MissingVariables);

    [Theory]
    [MemberData(nameof(Formats))]
    public void ImplicitPath_NotOnTheItem_FallsBackToTheData(string format) =>
        Assert.Empty(Validate(format, "{{#foreach lines}}", "{{config.limit}}", "{{/foreach}}").MissingVariables);

    [Theory]
    [MemberData(nameof(Formats))]
    public void JsonItems_MissingNestedValue_IsMissing(string format) =>
        Assert.Equal(new[] { "row.cell.nope" }, Validate(format, "{{#foreach row in json.rows}}", "{{row.cell.value}} {{row.cell.nope}}", "{{/foreach}}").MissingVariables);
}
