// Copyright (c) 2026 TriasDev GmbH & Co. KG
// Licensed under the MIT License. See LICENSE file in the project root for full license information.

using System.Diagnostics;
using TriasDev.Templify.Builder.Json;
using TriasDev.Templify.Core;

namespace TriasDev.Templify.Builder.Tests;

/// <summary>#302: Check, Preview and Patch stay fast and small on input the host does not control.</summary>
public sealed class InputLimitTests
{
    // Generous for slow CI runners; the allocation bound is the real guard.
    private static readonly TimeSpan _fast = TimeSpan.FromSeconds(3);
    private const long Small = 100L * 1024 * 1024;

    public static TheoryData<TemplateFormat> Formats => new TheoryData<TemplateFormat>(BuilderHarness.Formats);

    private sealed record Note(string Text);

    private sealed record Part(string Name, List<Note> Notes);

    private sealed record Line(string Description, List<Part> Parts);

    private sealed record Order(List<Line> Lines);

    private sealed record Root(Order Order);

    /// <summary>Runs <paramref name="action"/> and asserts it was fast and allocated little on this thread.</summary>
    internal static T Bounded<T>(Func<T> action)
    {
        long before = GC.GetAllocatedBytesForCurrentThread();
        Stopwatch watch = Stopwatch.StartNew();
        T result = action();
        watch.Stop();
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.True(watch.Elapsed < _fast, $"took {watch.Elapsed}");
        Assert.True(allocated < Small, $"allocated {allocated / (1024 * 1024)} MB");
        return result;
    }

    private static GeneratedTemplate IndexedUpload(TemplateFormat format, int loops) =>
        BuilderHarness.Build(new TestDefinition(t => t.Content(c =>
        {
            TemplatePath order = t.Data["order"];
            c.Paragraph(x => x.Value(order["lines[999].description"]));
            c.ForEach(order["lines"], "line", (line, b) =>
            {
                b.Paragraph(line["description"]);
                if (loops < 2)
                {
                    return;
                }

                b.ForEach(line["parts"], "part", (part, p) =>
                {
                    p.Paragraph(part["name"]);
                    if (loops < 3)
                    {
                        return;
                    }

                    p.ForEach(part["notes"], "note", (note, n) => n.Paragraph(note["text"]));
                });
            });
        })), format);

    [Theory]
    [InlineData(TemplateFormat.Docx, 2)]
    [InlineData(TemplateFormat.Docx, 3)]
    [InlineData(TemplateFormat.Odt, 3)]
    public void Check_IndexedPlaceholderAndNestedLoops_IsFastAndSmall(TemplateFormat format, int loops)
    {
        GeneratedTemplate upload = IndexedUpload(format, loops);
        TemplateCheckResult result = Bounded(() => TemplateInspector.Check(upload.OpenRead(), new TemplateCheckOptions { Data = DataCatalog.From<Root>() }));
        Assert.DoesNotContain(result.Problems, p => p.Severity == TemplateCheckSeverity.Error);
    }

    [Theory]
    [InlineData(99)]
    [InlineData(999)]
    public void Preview_DeepIndexedPath_IsFastAndSmall(int index)
    {
        string json = $$$"""
            { "templifyDefinition": 1, "identity": { "id": "deep", "version": 1 },
              "content": [ "{{c0[{{{index}}}].c1[{{{index}}}].c2[{{{index}}}].leaf}}" ] }
            """;
        TemplatePreview preview = Bounded(() => TemplateJson.Preview(json, new TemplateJsonImportOptions(), BuilderHarness.Options(TemplateFormat.Docx)));
        Assert.Equal(TemplateCheckStatus.Ok, preview.Check.Status);
        Assert.Equal("x", preview.Text!.Trim());
    }

    [Theory]
    [MemberData(nameof(Formats))]
    public void Witness_IndexedItemResolves_AndLoopsRunOnce(TemplateFormat format)
    {
        TestDefinition definition = new TestDefinition(t => t.Content(c =>
        {
            TemplatePath order = t.Data["order"];
            c.Paragraph(x => x.Text("at ").Value(order["lines[4].description"]));
            c.ForEach(order["lines"], "line", (line, b) => b.Paragraph(x => x.Text("item ").Value(line["description"])));
        }));
        GeneratedTemplate template = BuilderHarness.Build(definition, format);
        (_, byte[] filled) = BuilderHarness.BuildAndFill(definition, format, template.Contract.CreateWitness());
        List<string> texts = BuilderHarness.ParagraphTexts(format, filled);
        Assert.Contains("at x", texts);
        Assert.Single(texts, t => t == "item x");
    }
}

/// <summary>#302: the size of a JSON definition is limited (TB9206).</summary>
public sealed class DefinitionLimitTests
{
    private static string Definition(int paragraphs) =>
        """{ "templifyDefinition": 1, "identity": { "id": "size", "version": 1 }, "content": [ """
        + string.Join(", ", Enumerable.Repeat("\"Hello\"", paragraphs))
        + " ] }";

    // Values: the root, its version, the identity object with two values, the content array, one string per paragraph.
    private static int Values(int paragraphs) => 6 + paragraphs;

    [Fact]
    public void Length_JustBelow_Imports_JustAbove_IsTB9206()
    {
        string json = Definition(10);
        TemplateJson.Import(json, new TemplateJsonImportOptions { MaximumLength = json.Length });

        TemplateBuildException exception = Assert.Throws<TemplateBuildException>(() => TemplateJson.Import(json, new TemplateJsonImportOptions { MaximumLength = json.Length - 1 }));
        BuildDiagnostic error = Assert.Single(exception.Errors);
        Assert.Equal("TB9206", error.Code);
        Assert.Equal(string.Empty, error.Location);
    }

    [Fact]
    public void Values_JustBelow_Imports_JustAbove_IsTB9206()
    {
        string json = Definition(10);
        TemplateJson.Import(json, new TemplateJsonImportOptions { MaximumValues = Values(10) });

        TemplateBuildException exception = Assert.Throws<TemplateBuildException>(() => TemplateJson.Import(json, new TemplateJsonImportOptions { MaximumValues = Values(10) - 1 }));
        Assert.Equal("TB9206", Assert.Single(exception.Errors).Code);
    }

    [Fact]
    public void Defaults_AreDocumented()
    {
        TemplateJsonImportOptions options = new TemplateJsonImportOptions();
        Assert.Equal(1_000_000, options.MaximumLength);
        Assert.Equal(100_000, options.MaximumValues);
    }

    [Fact]
    public void CheckDefinition_ReportsTheLimit()
    {
        TemplateCheckResult result = TemplateInspector.CheckDefinition(Definition(10), new TemplateJsonImportOptions { Data = DataCatalog.From<object>(), MaximumValues = 5 });
        Assert.Equal(TemplateCheckStatus.Broken, result.Status);
        Assert.Equal("TB9206", Assert.Single(result.Problems).Code);
    }
}

/// <summary>#302: a JSON Patch cannot grow a definition without bound (TB9207 at the operation).</summary>
public sealed class PatchLimitTests
{
    private const string Definition = """{"templifyDefinition":1,"identity":{"id":"patch","version":1},"content":["Hello","World"]}""";

    private static TemplatePatchResult Patch(string patch, int maximumLength = 1_000_000) =>
        TemplateJson.Patch(Definition, patch, new TemplateJsonImportOptions { Data = DataCatalog.From<object>(), MaximumLength = maximumLength });

    private static TemplateCheckProblem Refused(TemplatePatchResult result, string location)
    {
        Assert.False(result.Applied);
        Assert.Equal(Definition, result.Json);
        TemplateCheckProblem problem = Assert.Single(result.Check.Problems);
        Assert.Equal("TB9207", problem.Code);
        Assert.Equal(location, problem.Location);
        return problem;
    }

    private static string Operations(IEnumerable<string> operations) => "[" + string.Join(",", operations) + "]";

    [Fact]
    public void SelfCopies_AreRefused()
    {
        string patch = Operations(Enumerable.Repeat("""{"op":"copy","from":"/content","path":"/content/-"}""", 23));
        TemplatePatchResult result = InputLimitTests.Bounded(() => Patch(patch));
        Refused(result, "/0");
    }

    [Fact]
    public void DoublingCopies_StopAtTheSizeLimit()
    {
        string patch = Operations(Enumerable.Range(0, 23).SelectMany(_ => new[]
        {
            """{"op":"copy","from":"/content","path":"/b"}""",
            """{"op":"copy","from":"/b","path":"/content/-"}""",
        }));
        TemplatePatchResult result = InputLimitTests.Bounded(() => Patch(patch));
        Assert.False(result.Applied);
        Assert.Equal("TB9207", Assert.Single(result.Check.Problems).Code);
    }

    [Fact]
    public void Size_JustBelow_Applies_JustAbove_IsRefused()
    {
        // The copied value "Hello" is 7 characters of JSON.
        const string patch = """[{"op":"copy","from":"/content/0","path":"/content/-"}]""";
        TemplatePatchResult fits = Patch(patch, Definition.Length + 7);
        Assert.True(fits.Applied);
        Assert.DoesNotContain(fits.Check.Problems, p => p.Code == "TB9207");

        Refused(Patch(patch, Definition.Length + 6), "/0");
    }

    [Fact]
    public void Removing_MakesRoomAgain()
    {
        const string patch = """[{"op":"remove","path":"/content/1"},{"op":"copy","from":"/content/0","path":"/content/-"}]""";
        Assert.True(Patch(patch, Definition.Length).Applied);
    }

    [Fact]
    public void CopyIntoItsOwnSource_IsRefused()
    {
        Refused(Patch("""[{"op":"add","path":"/x","value":{"a":[]}},{"op":"copy","from":"/x","path":"/x/a/-"}]"""), "/1");
    }

    [Fact]
    public void Operations_JustBelow_Apply_JustAbove_AreRefused()
    {
        const string test = """{"op":"test","path":"/templifyDefinition","value":1}""";
        Assert.True(Patch(Operations(Enumerable.Repeat(test, 1000))).Applied);
        Refused(Patch(Operations(Enumerable.Repeat(test, 1001))), "/1000");
    }

    [Fact]
    public void TooDeep_IsRefused_NoException()
    {
        string deep = new string('[', 60) + new string(']', 60);
        string patch = $$"""
            [{"op":"add","path":"/a","value":{{deep}}},
             {"op":"add","path":"/b","value":{{deep}}},
             {"op":"copy","from":"/a","path":"/b/0/0/0/0/0/-"}]
            """;
        Refused(Patch(patch), "/2");
    }
}
