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

/// <summary>#302: Check reads an upload within limits (TB9300 at the entry), counted while reading.</summary>
public sealed class UploadLimitTests
{
    public static TheoryData<TemplateFormat> Formats => new TheoryData<TemplateFormat>(BuilderHarness.Formats);

    private static byte[] Upload(TemplateFormat format, string text = "Hello") =>
        BuilderHarness.Build(new TestDefinition(t => t.Content(c => c.Paragraph(text))), format).Content.ToArray();

    private static TemplateCheckResult Check(byte[] upload, Func<TemplateCheckOptions, TemplateCheckOptions>? limits = null) =>
        TemplateInspector.Check(new MemoryStream(upload), (limits ?? (o => o))(new TemplateCheckOptions { Data = DataCatalog.From<object>() }));

    private static List<(string Name, long Length)> Entries(byte[] upload)
    {
        using System.IO.Compression.ZipArchive archive = new System.IO.Compression.ZipArchive(new MemoryStream(upload), System.IO.Compression.ZipArchiveMode.Read);
        return archive.Entries.Select(e => (e.FullName, e.Length)).ToList();
    }

    private static void AssertOk(TemplateCheckResult result) =>
        Assert.DoesNotContain(result.Problems, p => p.Severity == TemplateCheckSeverity.Error);

    private static TemplateCheckProblem AssertLimit(TemplateCheckResult result, string location)
    {
        TemplateCheckProblem problem = Assert.Single(result.Problems);
        Assert.Equal("TB9300", problem.Code);
        Assert.Equal(TemplateCheckSeverity.Error, problem.Severity);
        Assert.Equal(location, problem.Location);
        return problem;
    }

    /// <summary>The entry at which a running total of the selected entries first exceeds <paramref name="limit"/>.</summary>
    private static string Crossing(byte[] upload, long limit, Func<string, bool> counted)
    {
        long total = 0;
        foreach ((string name, long length) in Entries(upload).Where(e => counted(e.Name)))
        {
            total += length;
            if (total > limit)
            {
                return name;
            }
        }

        throw new InvalidOperationException("never crossed");
    }

    private static bool IsMarkup(string name) => name.EndsWith(".xml", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".rels", StringComparison.OrdinalIgnoreCase);

    [Fact]
    public void Defaults_AreDocumented()
    {
        TemplateCheckOptions options = new TemplateCheckOptions { Data = DataCatalog.From<object>() };
        Assert.Equal(1000, options.MaximumEntries);
        Assert.Equal(64L * 1024 * 1024, options.MaximumUnpackedSize);
        Assert.Equal(8L * 1024 * 1024, options.MaximumMarkupSize);
        Assert.Equal(20_000, options.MaximumParagraphLength);
    }

    [Theory]
    [MemberData(nameof(Formats))]
    public void Entries_JustBelow_Ok_JustAbove_TB9300(TemplateFormat format)
    {
        byte[] upload = Upload(format);
        List<(string Name, long Length)> entries = Entries(upload);
        AssertOk(Check(upload, o => o with { MaximumEntries = entries.Count }));
        AssertLimit(Check(upload, o => o with { MaximumEntries = entries.Count - 1 }), entries[^1].Name);
    }

    [Theory]
    [MemberData(nameof(Formats))]
    public void UnpackedSize_JustBelow_Ok_JustAbove_TB9300(TemplateFormat format)
    {
        byte[] upload = Upload(format);
        long total = Entries(upload).Sum(e => e.Length);
        AssertOk(Check(upload, o => o with { MaximumUnpackedSize = total }));
        AssertLimit(Check(upload, o => o with { MaximumUnpackedSize = total - 1 }), Crossing(upload, total - 1, _ => true));
    }

    [Theory]
    [MemberData(nameof(Formats))]
    public void MarkupSize_JustBelow_Ok_JustAbove_TB9300(TemplateFormat format)
    {
        byte[] upload = Upload(format);
        long markup = Entries(upload).Where(e => IsMarkup(e.Name)).Sum(e => e.Length);
        AssertOk(Check(upload, o => o with { MaximumMarkupSize = markup }));
        AssertLimit(Check(upload, o => o with { MaximumMarkupSize = markup - 1 }), Crossing(upload, markup - 1, IsMarkup));
    }

    [Theory]
    [MemberData(nameof(Formats))]
    public void ParagraphLength_JustBelow_Ok_JustAbove_TB9300(TemplateFormat format)
    {
        byte[] upload = Upload(format, new string('a', 100));
        AssertOk(Check(upload, o => o with { MaximumParagraphLength = 100 }));
        TemplateCheckProblem problem = AssertLimit(Check(upload, o => o with { MaximumParagraphLength = 99 }), BuilderHarness.MainPart(format) + ", paragraph 1");
        Assert.Contains("MaximumParagraphLength", problem.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ManyUnterminatedTags_InOneParagraph_AreFast()
    {
        byte[] upload = BuilderHarness.EditEntry(Upload(TemplateFormat.Docx, "PLACEHOLDER"), "word/document.xml",
            xml => xml.Replace("PLACEHOLDER", string.Concat(Enumerable.Repeat("{{#if a ", 80_000)), StringComparison.Ordinal));
        TemplateCheckResult result = InputLimitTests.Bounded(() => Check(upload));
        AssertLimit(result, "word/document.xml, paragraph 1");
    }

    [Fact]
    public void ALyingDeclaredSize_IsCountedWhileReading()
    {
        // The central directory says 1 byte for document.xml; the stream still yields the whole part.
        byte[] upload = Upload(TemplateFormat.Docx);
        long real = Entries(upload).Single(e => e.Name == "word/document.xml").Length;
        byte[] lying = SetDeclaredSize(upload, "word/document.xml", 1);
        TemplateCheckResult result = Check(lying, o => o with { MaximumUnpackedSize = real - 1 });
        Assert.Contains(result.Problems, p => p.Code == "TB9300" && p.Message.Contains("MaximumUnpackedSize", StringComparison.Ordinal));
    }

    /// <summary>Overwrites the uncompressed size of an entry in the local header and the central directory.</summary>
    private static byte[] SetDeclaredSize(byte[] zip, string name, uint size)
    {
        byte[] copy = (byte[])zip.Clone();
        byte[] nameBytes = System.Text.Encoding.UTF8.GetBytes(name);
        for (int i = 0; i + 46 < copy.Length; i++)
        {
            uint signature = BitConverter.ToUInt32(copy, i);
            if (signature == 0x04034b50 && copy.AsSpan(i + 30, nameBytes.Length).SequenceEqual(nameBytes))
            {
                BitConverter.TryWriteBytes(copy.AsSpan(i + 22, 4), size);
            }
            else if (signature == 0x02014b50 && copy.AsSpan(i + 46, Math.Min(nameBytes.Length, copy.Length - i - 46)).SequenceEqual(nameBytes))
            {
                BitConverter.TryWriteBytes(copy.AsSpan(i + 24, 4), size);
            }
        }

        return copy;
    }
}

/// <summary>#302: no definition within the import limits makes Preview, CheckDefinition or Check grow out of bounds.</summary>
public sealed class LimitPropertyTests
{
    private sealed record Root(System.Text.Json.JsonElement Data);

    public static TheoryData<int> Seeds => new TheoryData<int>(Enumerable.Range(0, 12));

    /// <summary>Loops nested <paramref name="depth"/> deep, and in the innermost body a path indexed at every level.</summary>
    private static string Definition(int depth, int index)
    {
        string indexed = "data." + string.Join(".", Enumerable.Range(0, depth).Select(level => $"c{level}[{index}]")) + ".leaf";
        string body = $$$"""[ "{{l{{{depth - 1}}}.leaf}} {{{{{indexed}}}}}" ]""";
        for (int level = depth - 1; level >= 0; level--)
        {
            string collection = level == 0 ? "data.c0" : $"l{level - 1}.c{level}";
            body = $$"""[ { "forEach": "{{collection}}", "as": "l{{level}}", "body": {{body}} } ]""";
        }

        return $$"""{ "templifyDefinition": 1, "identity": { "id": "nested", "version": 1 }, "content": {{body}} }""";
    }

    [Theory]
    [MemberData(nameof(Seeds))]
    public void RandomNestingAndIndexes_StayBounded(int seed)
    {
        Random random = new Random(302 + seed);
        int depth = random.Next(1, 7);
        int index = random.Next(0, 1000);
        string json = Definition(depth, index);
        TemplateJsonImportOptions import = new TemplateJsonImportOptions { Data = DataCatalog.From<Root>() };

        TemplatePreview preview = InputLimitTests.Bounded(() => TemplateJson.Preview(json, import, BuilderHarness.Options(TemplateFormat.Docx)));
        Assert.Equal(TemplateCheckStatus.Ok, preview.Check.Status);

        Assert.Equal(TemplateCheckStatus.Ok, InputLimitTests.Bounded(() => TemplateInspector.CheckDefinition(json, import)).Status);

        foreach (TemplateFormat format in BuilderHarness.Formats)
        {
            GeneratedTemplate upload = TemplateBuilder.Build(TemplateJson.Import(json, import), BuilderHarness.Options(format));
            TemplateCheckResult check = InputLimitTests.Bounded(() => TemplateInspector.Check(upload.OpenRead(), new TemplateCheckOptions { Data = DataCatalog.From<Root>() }));
            Assert.DoesNotContain(check.Problems, p => p.Severity == TemplateCheckSeverity.Error);
        }
    }
}
