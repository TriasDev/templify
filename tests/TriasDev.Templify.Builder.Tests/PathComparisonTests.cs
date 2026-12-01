// Copyright (c) 2026 TriasDev GmbH & Co. KG
// Licensed under the MIT License. See LICENSE file in the project root for full license information.

using TriasDev.Templify.Conditionals;
using TriasDev.Templify.Core;

namespace TriasDev.Templify.Builder.Tests;

/// <summary>#297: a path compared with another path, without a raw condition.</summary>
public sealed class PathComparisonTests
{
    private static readonly TemplatePath _a = TemplatePath.Root("a")["id"];
    private static readonly TemplatePath _b = TemplatePath.Root("b")["id"];

    public static TheoryData<TemplateFormat> Formats => new TheoryData<TemplateFormat>(BuilderHarness.Formats);

    public static TheoryData<string, Condition> Written => new TheoryData<string, Condition>
    {
        { "a.id = b.id", _a.Eq(_b) },
        { "a.id != b.id", _a.NotEq(_b) },
        { "a.id > b.id", _a.Gt(_b) },
        { "a.id >= b.id", _a.Ge(_b) },
        { "a.id < b.id", _a.Lt(_b) },
        { "a.id <= b.id", _a.Le(_b) },
        { "a.id contains b.id", _a.Contains(_b) },
        { "a.id startswith b.id", _a.StartsWith(_b) },
        { "a.id endswith b.id", _a.EndsWith(_b) },
        { "a.id = b.id and not (a.id > b.id)", _a.Eq(_b) & !_a.Gt(_b) },
        { "a.id = [in]", _a.Eq(TemplatePath.Root("in")) },
        { "a.id > [limit]", _a.Gt(TemplatePath.Root("limit")) },
        { "limit = a.id", TemplatePath.Root("limit").Eq(_a) },
        { "a.id = items[0].id", _a.Eq(TemplatePath.Root("items[0]")["id"]) },
    };

    [Theory]
    [MemberData(nameof(Written))]
    public void PathComparison_IsWrittenWithBothPaths(string expected, Condition condition)
    {
        Assert.Equal(expected, condition.ToString());
        Assert.True(new ConditionEvaluator().Validate(condition.ToString()).IsValid);
    }

    [Fact]
    public void PathComparison_ReadsBothPaths() =>
        Assert.Equal(new[] { _a, _b }, _a.Eq(_b).Paths);

    [Fact]
    public void RootAsOperand_Throws() =>
        Assert.Throws<InvalidOperationException>(() => _a.Eq(default(TemplatePath)));

    private static TestDefinition Owners() => new TestDefinition(t => t.Content(c =>
        c.ForEach(t.Data["owners"], "owner", (owner, b) =>
        {
            b.Paragraph(owner["name"]);
            b.ForEach(t.Data["entries"], "entry", (entry, e) =>
                e.If(entry["ownerId"].Eq(owner["id"]), x => x.Paragraph(entry["text"])));
        })));

    private const string OwnersData = """
        {
          "owners": [ { "id": 1, "name": "Ada" }, { "id": 2, "name": "Bo" } ],
          "entries": [ { "ownerId": 2, "text": "second" }, { "ownerId": 1, "text": "first" }, { "ownerId": 1, "text": "third" } ]
        }
        """;

    [Theory]
    [MemberData(nameof(Formats))]
    public void Fill_ComparesTheTwoValues(TemplateFormat format)
    {
        (GeneratedTemplate template, byte[] filled) = BuilderHarness.BuildAndFill(Owners(), format, OwnersData);
        Assert.Equal(new[] { "Ada", "first", "third", "Bo", "second" }, BuilderHarness.ParagraphTexts(format, filled).Where(p => p.Length > 0));
        Assert.Contains("entries[].ownerId", template.Contract.Entries.Select(e => e.Path));
        Assert.Contains("owners[].id", template.Contract.Entries.Select(e => e.Path));
    }

    [Theory]
    [MemberData(nameof(Formats))]
    public void Fill_ComparesNumbersNumerically(TemplateFormat format)
    {
        TestDefinition definition = new TestDefinition(t => t.Content(c =>
            c.If(t.Data["total"].Gt(t.Data["limit"]), b => b.Paragraph("over")).Else(b => b.Paragraph("within"))));
        (_, byte[] over) = BuilderHarness.BuildAndFill(definition, format, """{ "total": 10, "limit": 9.5 }""");
        (_, byte[] within) = BuilderHarness.BuildAndFill(definition, format, """{ "total": 10, "limit": 10.0 }""");
        Assert.Contains("over", BuilderHarness.ParagraphTexts(format, over));
        Assert.Contains("within", BuilderHarness.ParagraphTexts(format, within));
    }

    [Fact]
    public void RightOperandOutsideItsLoop_IsAnError()
    {
        LoopItem? escaped = null;
        TestDefinition definition = new TestDefinition(t => t.Content(c =>
        {
            c.ForEach(t.Data["owners"], "owner", (owner, b) =>
            {
                escaped = owner;
                b.Paragraph(owner["name"]);
            });
            c.If(t.Data["id"].Eq(escaped!["id"]), b => b.Paragraph("x"));
        }));
        Assert.ThrowsAny<Exception>(() => BuilderHarness.Build(definition, TemplateFormat.Docx));
    }

    [Theory]
    [MemberData(nameof(Formats))]
    public void Json_PathComparison_RoundTrips(TemplateFormat format)
    {
        const string json = """
            {
              "templifyDefinition": 1,
              "identity": { "id": "compare", "version": 1 },
              "content": [
                { "forEach": "owners", "as": "owner", "body": [
                  "{{owner.name}}",
                  { "forEach": "entries", "as": "entry", "body": [
                    { "if": "entry.ownerId = owner.id and entry.text != owner.name", "then": [ "{{entry.text}}" ] }
                  ] }
                ] }
              ]
            }
            """;
        Builder.ITemplateDefinition imported = Json.TemplateJson.Import(json);
        (_, byte[] filled) = BuilderHarness.BuildAndFill(imported, format, OwnersData);
        Assert.Equal(new[] { "Ada", "first", "third", "Bo", "second" }, BuilderHarness.ParagraphTexts(format, filled).Where(p => p.Length > 0));
        Assert.Contains("\"if\": \"entry.ownerId = owner.id and entry.text != owner.name\"", Json.TemplateJson.Export(imported, BuilderHarness.Options(format)).Json, StringComparison.Ordinal);
    }

    [Fact]
    public void Json_EscapedWordAfterAnOperatorIsAPath()
    {
        // A plain word stays an error (a forgotten quote, ConditionParserTests); [expected] is the top-level value.
        const string json = """
            {
              "templifyDefinition": 1,
              "identity": { "id": "compare", "version": 1 },
              "content": [ { "if": "status = [expected]", "then": [ "match" ] } ]
            }
            """;
        ITemplateDefinition imported = Json.TemplateJson.Import(json);
        GeneratedTemplate template = BuilderHarness.Build(imported, TemplateFormat.Docx);
        BuilderHarness.AssertInvariants(imported, template);
        Assert.Contains("expected", template.Contract.Entries.Select(e => e.Path));
    }

    [Theory]
    [MemberData(nameof(Formats))]
    public void LoopMetadataAsOperand_RoundTrips(TemplateFormat format)
    {
        TestDefinition definition = new TestDefinition(t => t.Content(c =>
            c.ForEach(t.Data["lines"], "line", (line, b) => b.If(line["position"].Eq(line.Loop.Index), x => x.Paragraph(line["name"])))));
        (_, byte[] filled) = BuilderHarness.BuildAndFill(definition, format, """{ "lines": [ { "position": 0, "name": "kept" }, { "position": 5, "name": "dropped" } ] }""");
        Assert.Contains("kept", BuilderHarness.ParagraphTexts(format, filled));
        Assert.DoesNotContain("dropped", BuilderHarness.ParagraphTexts(format, filled));
    }

    [Theory]
    [MemberData(nameof(Formats))]
    public void LoopItemAsOperand_RoundTrips(TemplateFormat format)
    {
        TestDefinition definition = new TestDefinition(t => t.Content(c =>
            c.ForEach(t.Data["tags"], "tag", (tag, b) => b.If(t.Data["chosen"].Contains(tag.Self), x => x.Paragraph(tag.Self)))));
        (_, byte[] filled) = BuilderHarness.BuildAndFill(definition, format, """{ "tags": [ "red", "blue" ], "chosen": [ "blue" ] }""");
        Assert.Contains("blue", BuilderHarness.ParagraphTexts(format, filled));
        Assert.DoesNotContain("red", BuilderHarness.ParagraphTexts(format, filled));
    }

    [Fact]
    public void Typed_PathComparison()
    {
        string? written = null;
        BuilderHarness.Build(new TestDefinition(t =>
        {
            TemplatePath<Pair> root = t.DataAs<Pair>();
            written = root.Path(p => p.Owner.Id).Eq(root.Path(p => p.Other.Id)).ToString();
            t.Content(c => c.Paragraph("x"));
        }), TemplateFormat.Docx);
        Assert.Equal("owner.id = other.id", written);
    }

    private sealed record Owner(int Id, string Name);

    private sealed record Pair(Owner Owner, Owner Other);
}
