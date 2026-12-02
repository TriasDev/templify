// Copyright (c) 2026 TriasDev GmbH & Co. KG
// Licensed under the MIT License. See LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace TriasDev.Templify.Builder.Tests;

/// <summary>
/// A JSON Schema (draft 2020-12) validator for the keywords <c>TemplateJson.Schema</c> writes: <c>$ref</c> into
/// <c>$defs</c>, <c>type</c>, <c>properties</c>, <c>required</c>, <c>additionalProperties</c>, <c>items</c>, <c>oneOf</c>,
/// <c>const</c>, <c>enum</c> and <c>pattern</c>. Any other keyword is an error, so the tests notice when the schema
/// writer starts using one. (A test-only replacement for a validator package with a commercial licence.)
/// </summary>
internal sealed class SchemaValidator
{
    private static readonly HashSet<string> _annotations = new HashSet<string>(StringComparer.Ordinal) { "$schema", "title", "description", "$defs" };

    private readonly JsonElement _root;

    public SchemaValidator(string schema)
    {
        _root = JsonDocument.Parse(schema).RootElement.Clone();
    }

    /// <summary>The problems of an instance, as "pointer: message"; empty when it is valid.</summary>
    public List<string> Validate(string instance)
    {
        using JsonDocument document = JsonDocument.Parse(instance);
        List<string> errors = new List<string>();
        Validate(_root, document.RootElement, string.Empty, errors);
        return errors;
    }

    private void Validate(JsonElement schema, JsonElement value, string at, List<string> errors)
    {
        if (schema.ValueKind == JsonValueKind.False)
        {
            errors.Add($"{at}: not allowed");
            return;
        }

        if (schema.ValueKind == JsonValueKind.True)
        {
            return;
        }

        foreach (JsonProperty keyword in schema.EnumerateObject())
        {
            switch (keyword.Name)
            {
                case "$ref":
                    Validate(Resolve(keyword.Value.GetString()!), value, at, errors);
                    break;
                case "type":
                    if (!HasType(value, keyword.Value.GetString()!))
                    {
                        errors.Add($"{at}: expected {keyword.Value.GetString()}, got {value.ValueKind}");
                    }

                    break;
                case "const":
                    if (!JsonElement.DeepEquals(keyword.Value, value))
                    {
                        errors.Add($"{at}: expected {keyword.Value.GetRawText()}");
                    }

                    break;
                case "enum":
                    if (!keyword.Value.EnumerateArray().Any(option => JsonElement.DeepEquals(option, value)))
                    {
                        errors.Add($"{at}: not one of {keyword.Value.GetRawText()}");
                    }

                    break;
                case "pattern":
                    if (value.ValueKind == JsonValueKind.String && !Regex.IsMatch(value.GetString()!, keyword.Value.GetString()!, RegexOptions.CultureInvariant))
                    {
                        errors.Add($"{at}: '{value.GetString()}' does not match {keyword.Value.GetString()}");
                    }

                    break;
                case "required":
                    if (value.ValueKind == JsonValueKind.Object)
                    {
                        foreach (JsonElement name in keyword.Value.EnumerateArray())
                        {
                            if (!value.TryGetProperty(name.GetString()!, out _))
                            {
                                errors.Add($"{at}: '{name.GetString()}' is required");
                            }
                        }
                    }

                    break;
                case "properties":
                    if (value.ValueKind == JsonValueKind.Object)
                    {
                        foreach (JsonProperty member in value.EnumerateObject())
                        {
                            if (keyword.Value.TryGetProperty(member.Name, out JsonElement memberSchema))
                            {
                                Validate(memberSchema, member.Value, at + "/" + member.Name, errors);
                            }
                        }
                    }

                    break;
                case "additionalProperties":
                    if (value.ValueKind == JsonValueKind.Object)
                    {
                        JsonElement? properties = schema.TryGetProperty("properties", out JsonElement p) ? p : null;
                        foreach (JsonProperty member in value.EnumerateObject().Where(m => properties is not { } known || !known.TryGetProperty(m.Name, out _)))
                        {
                            Validate(keyword.Value, member.Value, at + "/" + member.Name, errors);
                        }
                    }

                    break;
                case "items":
                    if (value.ValueKind == JsonValueKind.Array)
                    {
                        int i = 0;
                        foreach (JsonElement item in value.EnumerateArray())
                        {
                            Validate(keyword.Value, item, at + "/" + (i++).ToString(CultureInfo.InvariantCulture), errors);
                        }
                    }

                    break;
                case "oneOf":
                    List<List<string>> results = keyword.Value.EnumerateArray().Select(option =>
                    {
                        List<string> optionErrors = new List<string>();
                        Validate(option, value, at, optionErrors);
                        return optionErrors;
                    }).ToList();
                    int matches = results.Count(r => r.Count == 0);
                    if (matches != 1)
                    {
                        errors.Add($"{at}: matches {matches} of the oneOf options (exactly one expected); closest: {string.Join("; ", results.OrderBy(r => r.Count).First().Take(3))}");
                    }

                    break;
                default:
                    if (!_annotations.Contains(keyword.Name))
                    {
                        throw new NotSupportedException($"The schema uses '{keyword.Name}', which this test validator does not implement.");
                    }

                    break;
            }
        }
    }

    private JsonElement Resolve(string reference)
    {
        const string prefix = "#/$defs/";
        return reference.StartsWith(prefix, StringComparison.Ordinal) && _root.GetProperty("$defs").TryGetProperty(reference[prefix.Length..], out JsonElement target)
            ? target
            : reference == "#" ? _root : throw new NotSupportedException($"Unsupported $ref '{reference}'.");
    }

    private static bool HasType(JsonElement value, string type) => type switch
    {
        "string" => value.ValueKind == JsonValueKind.String,
        "boolean" => value.ValueKind is JsonValueKind.True or JsonValueKind.False,
        "object" => value.ValueKind == JsonValueKind.Object,
        "array" => value.ValueKind == JsonValueKind.Array,
        "number" => value.ValueKind == JsonValueKind.Number,
        "integer" => value.ValueKind == JsonValueKind.Number && value.TryGetDecimal(out decimal d) && d == decimal.Truncate(d),
        "null" => value.ValueKind == JsonValueKind.Null,
        _ => throw new NotSupportedException($"Unsupported type '{type}'."),
    };
}
