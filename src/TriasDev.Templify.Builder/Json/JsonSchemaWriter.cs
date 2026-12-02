// Copyright (c) 2026 TriasDev GmbH & Co. KG
// Licensed under the MIT License. See LICENSE file in the project root for full license information.

using System.Text.Json;
using System.Text.Json.Nodes;

namespace TriasDev.Templify.Builder.Json;

/// <summary>
/// Renders <see cref="JsonVocabulary"/> as a JSON Schema (draft 2020-12). Every construct is a <c>$defs</c> entry with
/// its keys, required keys and no others; block, row, cell, item and inline lists accept their constructs (each
/// identified by its required key) and the string shorthands. Conditions, paths and formats are strings: their grammar
/// is checked by the import, not by the schema.
/// </summary>
internal static class JsonSchemaWriter
{
    private const string Length = "-?[0-9]+(\\.[0-9]+)?(pt|mm|cm|in)";
    private const string Color = "(#[0-9A-Fa-f]{6}|\\$[^\\s]+)";

    public static string Write(ComponentCatalog? components)
    {
        JsonObject defs = new JsonObject
        {
            ["length"] = Pattern("^" + Length + "$", "A length with a unit: 6pt, 10mm, 2cm, 0.5in."),
            ["color"] = Pattern("^" + Color + "$", "#RRGGBB or a theme token $name."),
            ["line"] = Pattern("^" + Length + " " + Color + "$", "Thickness and colour: 0.5pt #D4D4D4."),
            ["padding"] = Pattern("^" + Length + "( " + Length + "){0,3}$", "One to four lengths in CSS order."),
            ["twoLengths"] = Pattern("^" + Length + " " + Length + "$", "Two lengths."),
        };

        foreach (Construct construct in JsonVocabulary.All)
        {
            defs[construct.Name] = construct.Name == "component" && components is not null
                ? Components(construct, components)
                : Object(construct);
        }

        // Group choices are named any…: "row", "item" and "cell" are also construct names.
        defs["anyBlock"] = OneOf(Group("block"), withString: true);
        defs["blocks"] = ArrayOf(Ref("anyBlock"));
        defs["anyItem"] = OneOf(Group("item"), withString: true);
        defs["items"] = ArrayOf(Ref("anyItem"));
        defs["anyRow"] = OneOf(Group("row"), withString: false);
        defs["rows"] = ArrayOf(Ref("anyRow"));
        defs["anyCell"] = OneOf(Group("cell"), withString: true);
        defs["cells"] = ArrayOf(Ref("anyCell"));
        defs["anyInline"] = OneOf(Group("inline"), withString: true);
        defs["inlines"] = new JsonObject { ["oneOf"] = new JsonArray(new JsonObject { ["type"] = "string" }, ArrayOf(Ref("anyInline"))) };
        defs["anyTextInline"] = OneOf(["text", "inlineIf"], withString: true);
        defs["textInlines"] = new JsonObject { ["oneOf"] = new JsonArray(new JsonObject { ["type"] = "string" }, ArrayOf(Ref("anyTextInline"))) };

        JsonObject schema = new JsonObject
        {
            ["$schema"] = "https://json-schema.org/draft/2020-12/schema",
            ["title"] = "Templify template definition, format " + ModelJsonWriter.FormatVersion.ToString(System.Globalization.CultureInfo.InvariantCulture),
            ["$ref"] = "#/$defs/definition",
            ["$defs"] = defs,
        };
        return schema.ToJsonString(new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
    }

    private static IEnumerable<string> Group(string group) =>
        JsonVocabulary.All.Where(c => c.Group == group && c.Discriminator is not null).Select(c => c.Name);

    private static JsonObject Object(Construct construct)
    {
        JsonObject properties = new JsonObject();
        foreach (VocabularyKey key in construct.Keys)
        {
            JsonObject value = Value(key, construct);
            value["description"] = key.Description;
            properties[key.Name] = value;
        }

        JsonObject result = new JsonObject
        {
            ["type"] = "object",
            ["description"] = construct.Description,
            ["properties"] = properties,
            ["additionalProperties"] = false,
        };
        string[] required = construct.Keys.Where(k => k.Required).Select(k => k.Name).ToArray();
        if (required.Length > 0)
        {
            result["required"] = new JsonArray(required.Select(r => (JsonNode)r!).ToArray());
        }

        return result;
    }

    /// <summary>The schema of one key's value.</summary>
    private static JsonObject Value(VocabularyKey key, Construct owner) => key.Kind switch
    {
        ValueKind.Text or ValueKind.Template or ValueKind.Name or ValueKind.Path or ValueKind.Format or ValueKind.StyleId => new JsonObject { ["type"] = "string" },
        ValueKind.Number => new JsonObject { ["type"] = "number" },
        ValueKind.Integer => new JsonObject { ["type"] = "integer" },
        ValueKind.True => new JsonObject { ["const"] = true },
        ValueKind.Boolean => new JsonObject { ["type"] = "boolean" },
        ValueKind.Length => Ref("length"),
        ValueKind.Color => Ref("color"),
        ValueKind.Line => Ref("line"),
        ValueKind.Edges => new JsonObject { ["oneOf"] = new JsonArray(Ref("line"), Ref("edges")) },
        ValueKind.Padding => Ref("padding"),
        ValueKind.PageSize => new JsonObject { ["oneOf"] = new JsonArray(new JsonObject { ["enum"] = new JsonArray("A4", "A5", "Letter", "Legal") }, Ref("pageSize")) },
        ValueKind.TwoLengths => Ref("twoLengths"),
        ValueKind.Font => new JsonObject { ["oneOf"] = new JsonArray(new JsonObject { ["type"] = "string" }, Ref("font")) },
        ValueKind.Condition => new JsonObject { ["oneOf"] = new JsonArray(new JsonObject { ["type"] = "string" }, Ref("rawCondition")) },
        ValueKind.Blocks => Ref("blocks"),
        ValueKind.BlocksOrNone => new JsonObject { ["oneOf"] = new JsonArray(new JsonObject { ["const"] = "none" }, Ref("blocks")) },
        ValueKind.BlocksOrText => new JsonObject { ["oneOf"] = new JsonArray(new JsonObject { ["type"] = "string" }, Ref("blocks")) },
        ValueKind.Inlines => Ref("inlines"),
        ValueKind.TextInlines => Ref("textInlines"),
        ValueKind.Rows => Ref("rows"),
        ValueKind.Cells => Ref("cells"),
        ValueKind.Items => Ref("items"),
        ValueKind.Branches => ArrayOf(Branch(owner)),
        ValueKind.Columns => ArrayOf(new JsonObject { ["oneOf"] = new JsonArray(new JsonObject { ["type"] = "number" }, Ref("length")) }),
        ValueKind.Map => key.Construct is { } inner
            ? new JsonObject { ["type"] = "object", ["additionalProperties"] = Ref(inner) }
            : new JsonObject { ["type"] = "object" },
        ValueKind.List => key.Construct is { } inner ? ArrayOf(Ref(inner)) : new JsonObject { ["type"] = "array" },
        _ => key.Construct is { } inner ? Ref(inner) : new JsonObject { ["type"] = "object" },
    };

    /// <summary>An elseIf branch whose then takes what the owning conditional's then takes.</summary>
    private static JsonObject Branch(Construct owner)
    {
        VocabularyKey then = owner.Keys.Single(k => k.Name == "then");
        return new JsonObject
        {
            ["type"] = "object",
            ["properties"] = new JsonObject
            {
                ["if"] = Value(new VocabularyKey("if", ValueKind.Condition, false, string.Empty), owner),
                ["then"] = Value(then, owner),
            },
            ["required"] = new JsonArray("if", "then"),
            ["additionalProperties"] = false,
        };
    }

    /// <summary>A component reference per registered component: its name and its parameters.</summary>
    private static JsonObject Components(Construct construct, ComponentCatalog components)
    {
        JsonArray choices = new JsonArray();
        foreach (ComponentCatalog.Registration registration in components.Registrations)
        {
            JsonObject parameters = new JsonObject();
            foreach ((string name, Type type) in registration.ParameterTypes())
            {
                parameters[name] = Parameter(type);
            }

            JsonObject properties = new JsonObject { ["component"] = new JsonObject { ["const"] = registration.Name } };
            JsonArray required = new JsonArray("component");
            if (parameters.Count > 0)
            {
                properties["params"] = new JsonObject
                {
                    ["type"] = "object",
                    ["properties"] = parameters,
                    ["required"] = new JsonArray(parameters.Select(p => (JsonNode)p.Key!).ToArray()),
                    ["additionalProperties"] = false,
                };
                required.Add("params");
            }

            choices.Add(new JsonObject { ["type"] = "object", ["properties"] = properties, ["required"] = required, ["additionalProperties"] = false });
        }

        return new JsonObject { ["description"] = construct.Description, ["oneOf"] = choices };
    }

    private static JsonObject Parameter(Type type)
    {
        type = Nullable.GetUnderlyingType(type) ?? type;
        if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(IReadOnlyList<>))
        {
            return ArrayOf(Parameter(type.GetGenericArguments()[0]));
        }

        if (type.IsEnum)
        {
            return new JsonObject { ["enum"] = new JsonArray(Enum.GetNames(type).Select(n => (JsonNode)(char.ToLowerInvariant(n[0]) + n[1..]))!.ToArray()) };
        }

        return type == typeof(bool) ? new JsonObject { ["type"] = "boolean" }
            : type == typeof(int) || type == typeof(long) ? new JsonObject { ["type"] = "integer" }
            : type == typeof(double) || type == typeof(decimal) ? new JsonObject { ["type"] = "number" }
            : type == typeof(Builder.Length) ? Ref("length")
            : type == typeof(Builder.Color) ? Ref("color")
            : new JsonObject { ["type"] = "string" };
    }

    private static JsonObject OneOf(IEnumerable<string> constructs, bool withString)
    {
        JsonArray choices = new JsonArray();
        if (withString)
        {
            choices.Add(new JsonObject { ["type"] = "string" });
        }

        foreach (string name in constructs)
        {
            choices.Add(Ref(name));
        }

        return new JsonObject { ["oneOf"] = choices };
    }

    private static JsonObject Ref(string name) => new JsonObject { ["$ref"] = "#/$defs/" + name };

    private static JsonObject ArrayOf(JsonObject items) => new JsonObject { ["type"] = "array", ["items"] = items };

    private static JsonObject Pattern(string pattern, string description) =>
        new JsonObject { ["type"] = "string", ["pattern"] = pattern, ["description"] = description };
}
