// Copyright (c) 2026 TriasDev GmbH & Co. KG
// Licensed under the MIT License. See LICENSE file in the project root for full license information.

using System.Text.Json;

namespace TriasDev.Templify.Builder.Json;

/// <summary>Renders <see cref="JsonVocabulary"/> (and the host's components and data) as the description an agent reads.</summary>
internal static class TemplateJsonDescribe
{
    public static string Write(TemplateJsonDescribeOptions options)
    {
        using MemoryStream stream = new MemoryStream();
        using (Utf8JsonWriter json = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }))
        {
            json.WriteStartObject();
            json.WriteNumber("formatVersion", ModelJsonWriter.FormatVersion);
            json.WriteString("about", "A Templify template definition: JSON that builds a DOCX and an ODT template. Blocks are paragraphs, tables, lists, boxes, conditionals and loops; text holds {{data.path}} values and [[key]] texts. Each construct below lists where it is written (in), the key that identifies it (key) and its keys.");
            // An index first: the construct names by where they are written, to find the right one quickly.
            json.WriteStartObject("index");
            foreach (IGrouping<string, Construct> group in JsonVocabulary.All.GroupBy(c => c.Group))
            {
                json.WriteStartArray(group.Key);
                foreach (Construct construct in group)
                {
                    json.WriteStringValue(construct.Name);
                }

                json.WriteEndArray();
            }

            json.WriteEndObject();
            json.WriteStartObject("values");
            foreach ((string name, string description) in JsonVocabulary.Values)
            {
                json.WriteString(name, description);
            }

            json.WriteEndObject();
            json.WriteStartArray("constructs");
            foreach (Construct construct in JsonVocabulary.All)
            {
                json.WriteStartObject();
                json.WriteString("name", construct.Name);
                json.WriteString("in", construct.Group);
                if (construct.Discriminator is { } key)
                {
                    json.WriteString("key", key);
                }

                json.WriteString("description", construct.Description);
                json.WriteStartArray("keys");
                foreach (VocabularyKey k in construct.Keys)
                {
                    json.WriteStartObject();
                    json.WriteString("name", k.Name);
                    json.WriteString("value", Kind(k.Kind));
                    json.WriteBoolean("required", k.Required);
                    if (k.Construct is { } inner)
                    {
                        json.WriteString("construct", inner);
                    }

                    json.WriteString("description", k.Description);
                    json.WriteEndObject();
                }

                json.WriteEndArray();
                json.WritePropertyName("example");
                using (JsonDocument example = JsonDocument.Parse(construct.Example))
                {
                    example.RootElement.WriteTo(json);
                }

                json.WriteEndObject();
            }

            json.WriteEndArray();
            if (options.Components is { } components)
            {
                json.WriteStartArray("components");
                foreach (ComponentCatalog.Registration registration in components.Registrations)
                {
                    json.WriteStartObject();
                    json.WriteString("name", registration.Name);
                    json.WriteStartArray("parameters");
                    foreach ((string name, string type) in registration.DescribeParameters())
                    {
                        json.WriteStartObject();
                        json.WriteString("name", name);
                        json.WriteString("type", type);
                        json.WriteEndObject();
                    }

                    json.WriteEndArray();
                    json.WriteEndObject();
                }

                json.WriteEndArray();
            }

            if (options.Data is { } data)
            {
                json.WritePropertyName("data");
                using JsonDocument catalog = JsonDocument.Parse(data.ToJson());
                catalog.RootElement.WriteTo(json);
            }

            json.WriteEndObject();
        }

        return System.Text.Encoding.UTF8.GetString(stream.ToArray());
    }

    /// <summary>The value kind as the description names it: camelCase.</summary>
    internal static string Kind(ValueKind kind)
    {
        string name = kind.ToString();
        return char.ToLowerInvariant(name[0]) + name[1..];
    }
}
