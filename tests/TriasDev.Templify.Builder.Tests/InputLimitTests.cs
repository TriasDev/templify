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
