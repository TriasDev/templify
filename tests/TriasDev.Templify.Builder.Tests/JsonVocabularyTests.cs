// Copyright (c) 2026 TriasDev GmbH & Co. KG
// Licensed under the MIT License. See LICENSE file in the project root for full license information.

using System.Text.Json;
using System.Text.Json.Nodes;
using TriasDev.Templify.Builder.Json;
using TriasDev.Templify.Builder.Sample;
using TriasDev.Templify.Core;

namespace TriasDev.Templify.Builder.Tests;

/// <summary>#274: the vocabulary an agent reads (Describe) matches what the JSON reader accepts.</summary>
public sealed class JsonVocabularyTests
{
    private const string AssetKey = "sha256:test-logo";
    private const string FontKey = "sha256:test-font";

    public static TheoryData<string> Constructs => new TheoryData<string>(JsonVocabulary.All.Select(c => c.Name));

    internal static TemplateJsonImportOptions ImportOptions => new TemplateJsonImportOptions
    {
        Assets = new Dictionary<string, byte[]> { [AssetKey] = ImageTests.Png, [FontKey] = FontBytes() },
        AllowRawXml = true,
        Components = SampleRunner.Components,
        Shared = [BrandTheme.CreateDefault()],
    };

    private static byte[] FontBytes()
    {
        using Stream stream = typeof(JsonVocabularyTests).Assembly.GetManifestResourceStream("TemplifyEmbedTest-Regular.ttf")!;
        using MemoryStream copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }

    /// <summary>A definition with the construct's example (or <paramref name="value"/>) placed where it is written.</summary>
    internal static string Place(Construct construct, JsonNode value)
    {
        if (construct.Name == "definition")
        {
            return value.ToJsonString();
        }

        JsonObject root = JsonNode.Parse($$"""
            {
              "templifyDefinition": 1,
              "identity": { "id": "vocabulary", "version": 1 },
              "assets": { "logo": "{{AssetKey}}", "bodyFont": "{{FontKey}}" },
              "texts": { "title": { "en": "Title" }, "customer": { "en": "Customer" }, "footer": { "en": "Footer" } },
              "theme": { "colors": { "accent": "#1F4E79" }, "fonts": { "body": "Liberation Sans" } },
              "styles": {
                "paragraph": {
                  "Body": { "name": "Body Copy" },
                  "Heading": { "name": "Heading Line", "outlineLevel": 1 },
                  "TocPart": { "name": "Contents Part" }
                },
                "character": { "Strong": { "name": "Strong Text", "bold": true } },
                "table": { "Grid": { "rowRule": "0.5pt #D4D4D4" } },
                "box": { "Panel": { "border": "1pt #C0C0C0" } },
                "list": { "Bullets": { "itemStyle": "Body", "levels": [
                  { "level": 0, "bullet": "•", "indent": "6mm", "hanging": "4mm" },
                  { "level": 1, "bullet": "–", "indent": "12mm", "hanging": "4mm" } ] } }
              },
              "content": []
            }
            """)!.AsObject();
        JsonObject styles = root["styles"]!.AsObject();
        JsonArray content = root["content"]!.AsArray();
        JsonNode Wrap(string json) => JsonNode.Parse(json.Replace("@", value.ToJsonString(), StringComparison.Ordinal))!;
        switch (construct.Name)
        {
            case "properties":
                root["properties"] = value;
                break;
            case "theme":
                root["theme"] = value;
                break;
            case "font":
                styles["defaults"] = Wrap("""{ "font": @ }""");
                break;
            case "styles":
                root["styles"] = value;
                break;
            case "defaults":
                styles["defaults"] = value;
                break;
            case "paragraphStyle":
                styles["paragraph"]!["Placed"] = value;
                break;
            case "characterStyle":
                styles["character"]!["Placed"] = value;
                break;
            case "tableStyle":
                styles["table"]!["Placed"] = value;
                break;
            case "boxStyle":
                styles["box"]!["Placed"] = value;
                break;
            case "listStyle":
                styles["list"]!["Placed"] = value;
                break;
            case "listLevel":
                styles["list"]!["Placed"] = Wrap("""{ "levels": [ @ ] }""");
                break;
            case "edges":
                styles["table"]!["Placed"] = Wrap("""{ "outerBorder": @ }""");
                break;
            case "page":
                root["page"] = value;
                break;
            case "pageSize":
                root["page"] = Wrap("""{ "size": @ }""");
                break;
            case "firstPage":
                root["page"] = Wrap("""{ "firstPage": @ }""");
                break;
            case "branch":
                content.Add(Wrap("""{ "if": "flag", "then": [ "x" ], "elseIf": [ @ ] }"""));
                break;
            case "ruleLine":
                content.Add(Wrap("""{ "rule": @ }"""));
                break;
            case "tocOptions":
                content.Add(Wrap("""{ "toc": @ }"""));
                break;
            case "rawXml":
                content.Add(Wrap("""{ "raw": @ }"""));
                break;
            case "rawCondition":
                content.Add(Wrap("""{ "if": @, "then": [ "x" ] }"""));
                break;
            default:
                content.Add(construct.Group switch
                {
                    "block" => value,
                    "item" => Wrap("""{ "style": "Bullets", "list": [ @ ] }"""),
                    "row" => Wrap("""{ "columns": [ 1, 1 ], "table": [ @ ] }"""),
                    "cell" => Wrap("""{ "columns": [ 1, 1 ], "table": [ { "row": [ @ ] } ] }"""),
                    "inline" => Wrap("""{ "paragraph": [ @ ] }"""),
                    _ => throw new InvalidOperationException($"No place for {construct.Name}."),
                });
                break;
        }

        return root.ToJsonString();
    }

    private static Construct Find(string name) => JsonVocabulary.All.Single(c => c.Name == name);

    [Theory]
    [MemberData(nameof(Constructs))]
    public void EveryConstruct_ExampleImportsAndBuilds(string name)
    {
        Construct construct = Find(name);
        ITemplateDefinition definition = TemplateJson.Import(Place(construct, JsonNode.Parse(construct.Example)!), ImportOptions);
        TemplateBuilder.Build(definition, BuilderHarness.Options(TemplateFormat.Docx));
    }

    [Theory]
    [MemberData(nameof(Constructs))]
    public void EveryConstruct_KeysMatchTheReader(string name)
    {
        Construct construct = Find(name);
        JsonObject example = JsonNode.Parse(construct.Example)!.AsObject();
        example["zzzUnknown"] = 1;
        TemplateBuildException error = Assert.Throws<TemplateBuildException>(() => TemplateJson.Import(Place(construct, example), ImportOptions));
        string message = Assert.Single(error.Errors, e => e.Message.Contains("'zzzUnknown'", StringComparison.Ordinal)).Message;
        string allowed = message[(message.IndexOf("allowed here: ", StringComparison.Ordinal) + "allowed here: ".Length)..].TrimEnd('.');
        Assert.Equal(allowed.Split(", ").Order(StringComparer.Ordinal), construct.Keys.Select(k => k.Name).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void ConstructNames_AreUnique() =>
        Assert.Equal(JsonVocabulary.All.Count, JsonVocabulary.All.Select(c => c.Name).Distinct().Count());

    [Fact]
    public void Describe_ListsConstructsAndValues()
    {
        using JsonDocument description = JsonDocument.Parse(TemplateJson.Describe());
        JsonElement root = description.RootElement;
        Assert.Equal(1, root.GetProperty("formatVersion").GetInt32());
        JsonElement table = root.GetProperty("constructs").EnumerateArray().Single(c => c.GetProperty("name").GetString() == "table");
        Assert.Equal("block", table.GetProperty("in").GetString());
        Assert.Equal("table", table.GetProperty("key").GetString());
        Assert.Contains(table.GetProperty("keys").EnumerateArray(), k => k.GetProperty("name").GetString() == "columns" && k.GetProperty("required").GetBoolean());
        Assert.Equal(JsonValueKind.Object, table.GetProperty("example").ValueKind);
        Assert.True(root.GetProperty("values").TryGetProperty("condition", out _));
        Assert.False(root.TryGetProperty("components", out _));
        Assert.False(root.TryGetProperty("data", out _));
    }

    [Fact]
    public void Describe_StartsWithAnIndexOfConstructsByGroup()
    {
        using JsonDocument description = JsonDocument.Parse(TemplateJson.Describe());
        JsonElement index = description.RootElement.GetProperty("index");
        Assert.Contains("table", index.GetProperty("block").EnumerateArray().Select(e => e.GetString()));
        Assert.Contains("forEachRow", index.GetProperty("row").EnumerateArray().Select(e => e.GetString()));
        Assert.Equal(JsonVocabulary.All.Count, index.EnumerateObject().Sum(g => g.Value.GetArrayLength()));
    }

    [Fact]
    public void Describe_ListsRegisteredComponents()
    {
        using JsonDocument description = JsonDocument.Parse(TemplateJson.Describe(new TemplateJsonDescribeOptions { Components = SampleRunner.Components }));
        JsonElement[] components = description.RootElement.GetProperty("components").EnumerateArray().ToArray();
        Assert.Equal(new[] { "address", "terms" }, components.Select(c => c.GetProperty("name").GetString()));
        JsonElement parameter = Assert.Single(components[0].GetProperty("parameters").EnumerateArray());
        Assert.Equal(("address", "path"), (parameter.GetProperty("name").GetString(), parameter.GetProperty("type").GetString()));
        Assert.Empty(components[1].GetProperty("parameters").EnumerateArray());
    }

    [Fact]
    public void Describe_IncludesDataWhenGiven()
    {
        using JsonDocument description = JsonDocument.Parse(TemplateJson.Describe(new TemplateJsonDescribeOptions { Data = DataCatalog.From<OrderData>() }));
        Assert.Contains(description.RootElement.GetProperty("data").GetProperty("paths").EnumerateArray(), p => p.GetProperty("path").GetString() == "order.customer.name");
    }

    [Fact]
    public void Describe_IsDeterministic() =>
        Assert.Equal(TemplateJson.Describe(new TemplateJsonDescribeOptions { Components = SampleRunner.Components }), TemplateJson.Describe(new TemplateJsonDescribeOptions { Components = SampleRunner.Components }));
}
