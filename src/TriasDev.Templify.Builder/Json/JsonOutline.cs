// Copyright (c) 2026 TriasDev GmbH & Co. KG
// Licensed under the MIT License. See LICENSE file in the project root for full license information.

using System.Text.Json;
using System.Text.Json.Nodes;

namespace TriasDev.Templify.Builder.Json;

/// <summary>The outline of a definition: its blocks, rows, cells and items with pointers and short labels.</summary>
internal static class JsonOutline
{
    private const int LabelLength = 40;

    public static List<TemplateJsonNode> Build(string json)
    {
        if (Parse(json) is not JsonObject root)
        {
            throw new ArgumentException("A definition is a JSON object.", nameof(json));
        }

        List<TemplateJsonNode> nodes = new List<TemplateJsonNode>();
        if (root["page"] is JsonObject page)
        {
            foreach (string part in new[] { "header", "footer" })
            {
                Blocks(nodes, page[part], "/page/" + part, 0);
            }

            if (page["firstPage"] is JsonObject first)
            {
                Blocks(nodes, first["header"], "/page/firstPage/header", 0);
                Blocks(nodes, first["footer"], "/page/firstPage/footer", 0);
            }
        }

        Blocks(nodes, root["content"], "/content", 0);
        return nodes;
    }

    /// <summary>Parses a definition, reporting malformed JSON as an argument error.</summary>
    public static JsonNode Parse(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        try
        {
            return JsonNode.Parse(json) ?? throw new ArgumentException("The JSON is null.", nameof(json));
        }
        catch (JsonException exception)
        {
            throw new ArgumentException("The text is not JSON: " + exception.Message, nameof(json), exception);
        }
    }

    private static void Blocks(List<TemplateJsonNode> nodes, JsonNode? blocks, string at, int depth)
    {
        if (blocks is not JsonArray list)
        {
            return;
        }

        for (int i = 0; i < list.Count; i++)
        {
            Block(nodes, list[i], at + "/" + i.ToString(System.Globalization.CultureInfo.InvariantCulture), depth);
        }
    }

    private static void Block(List<TemplateJsonNode> nodes, JsonNode? block, string at, int depth)
    {
        if (block is JsonValue value && value.TryGetValue(out string? text))
        {
            nodes.Add(new TemplateJsonNode(at, "paragraph", Short(text), depth));
            return;
        }

        if (block is not JsonObject o)
        {
            return;
        }

        string kind = Kind(o, ["paragraph", "pageBreak", "spacer", "if", "forEach", "section", "component", "list", "box", "table", "rule", "toc", "raw"]);
        nodes.Add(new TemplateJsonNode(at, kind, BlockLabel(kind, o), depth));
        switch (kind)
        {
            case "section":
                Blocks(nodes, o["blocks"], at + "/blocks", depth + 1);
                break;
            case "forEach":
                Blocks(nodes, o["body"], at + "/body", depth + 1);
                break;
            case "box":
                Blocks(nodes, o["box"], at + "/box", depth + 1);
                break;
            case "if":
                Branches(nodes, o, at, depth, Blocks);
                break;
            case "list":
                Items(nodes, o["list"], at + "/list", depth + 1);
                break;
            case "table":
                Rows(nodes, o["table"], at + "/table", depth + 1);
                break;
        }
    }

    /// <summary>then, every elseIf (its own node) and else, each holding what <paramref name="children"/> lists.</summary>
    private static void Branches(List<TemplateJsonNode> nodes, JsonObject o, string at, int depth, Action<List<TemplateJsonNode>, JsonNode?, string, int> children)
    {
        children(nodes, o["then"], at + "/then", depth + 1);
        if (o["elseIf"] is JsonArray branches)
        {
            for (int i = 0; i < branches.Count; i++)
            {
                string branchAt = at + "/elseIf/" + i.ToString(System.Globalization.CultureInfo.InvariantCulture);
                nodes.Add(new TemplateJsonNode(branchAt, "elseIf", Condition((branches[i] as JsonObject)?["if"]), depth + 1));
                children(nodes, (branches[i] as JsonObject)?["then"], branchAt + "/then", depth + 2);
            }
        }

        children(nodes, o["else"], at + "/else", depth + 1);
    }

    private static void Items(List<TemplateJsonNode> nodes, JsonNode? items, string at, int depth)
    {
        if (items is not JsonArray list)
        {
            return;
        }

        for (int i = 0; i < list.Count; i++)
        {
            string itemAt = at + "/" + i.ToString(System.Globalization.CultureInfo.InvariantCulture);
            switch (list[i])
            {
                case JsonValue value when value.TryGetValue(out string? text):
                    nodes.Add(new TemplateJsonNode(itemAt, "item", Short(text), depth));
                    break;
                case JsonObject o when o.ContainsKey("forEach"):
                    nodes.Add(new TemplateJsonNode(itemAt, "forEach", Loop(o, "forEach"), depth));
                    Items(nodes, o["items"], itemAt + "/items", depth + 1);
                    break;
                case JsonObject o when o.ContainsKey("if"):
                    nodes.Add(new TemplateJsonNode(itemAt, "if", Condition(o["if"]), depth));
                    Branches(nodes, o, itemAt, depth, Items);
                    break;
                case JsonObject o:
                    nodes.Add(new TemplateJsonNode(itemAt, "item", Short(Text(o["item"])), depth));
                    break;
            }
        }
    }

    private static void Rows(List<TemplateJsonNode> nodes, JsonNode? rows, string at, int depth)
    {
        if (rows is not JsonArray list)
        {
            return;
        }

        for (int i = 0; i < list.Count; i++)
        {
            string rowAt = at + "/" + i.ToString(System.Globalization.CultureInfo.InvariantCulture);
            if (list[i] is not JsonObject o)
            {
                continue;
            }

            if (o.ContainsKey("forEachRow"))
            {
                nodes.Add(new TemplateJsonNode(rowAt, "forEachRow", Loop(o, "forEachRow"), depth));
                Rows(nodes, o["rows"], rowAt + "/rows", depth + 1);
            }
            else if (o.ContainsKey("rowsIf"))
            {
                nodes.Add(new TemplateJsonNode(rowAt, "rowsIf", Condition(o["rowsIf"]), depth));
                Branches(nodes, o, rowAt, depth, Rows);
            }
            else
            {
                JsonArray cells = o["row"] as JsonArray ?? [];
                // The columns it covers first (spans count), so adding a column shows which rows still need a cell.
                int columns = cells.Sum(c => c is JsonObject co && co["span"] is JsonValue span && span.TryGetValue(out int n) ? n : 1);
                string label = columns.ToString(System.Globalization.CultureInfo.InvariantCulture) + " columns: "
                    + Short(string.Join(" | ", cells.Select(c => c is JsonObject co ? Text(co["content"]) : Text(c))));
                nodes.Add(new TemplateJsonNode(rowAt, o["header"]?.GetValueKind() == JsonValueKind.True ? "headerRow" : "row", label, depth));
                for (int c = 0; c < cells.Count; c++)
                {
                    // A cell with blocks of its own is listed with them; a one-paragraph cell is in the row's label.
                    if (cells[c] is JsonObject cell && cell["content"] is JsonArray content)
                    {
                        string cellAt = rowAt + "/row/" + c.ToString(System.Globalization.CultureInfo.InvariantCulture);
                        nodes.Add(new TemplateJsonNode(cellAt, "cell", Short(Text(content)), depth + 1));
                        Blocks(nodes, content, cellAt + "/content", depth + 2);
                    }
                }
            }
        }
    }

    private static string Kind(JsonObject o, string[] keys) => keys.FirstOrDefault(o.ContainsKey) ?? "unknown";

    private static string BlockLabel(string kind, JsonObject o) => kind switch
    {
        "paragraph" => Short((Str(o["style"]) is { } style ? style + ": " : string.Empty) + Text(o["paragraph"])),
        "section" => Str(o["section"]) ?? string.Empty,
        "if" => Condition(o["if"]),
        "forEach" => Loop(o, "forEach"),
        "component" => Str(o["component"]) ?? string.Empty,
        "list" or "box" => Str(o["style"]) ?? string.Empty,
        "table" => (Str(o["style"]) is { } tableStyle ? tableStyle + ", " : string.Empty) + ((o["columns"] as JsonArray)?.Count ?? 0).ToString(System.Globalization.CultureInfo.InvariantCulture) + " columns",
        "rule" => Str((o["rule"] as JsonObject)?["line"]) ?? string.Empty,
        "spacer" => Str(o["spacer"]) ?? string.Empty,
        "toc" => "up to level " + ((o["toc"] as JsonObject)?["maxLevel"] is JsonValue level && level.TryGetValue(out int maxLevel) ? maxLevel : 3).ToString(System.Globalization.CultureInfo.InvariantCulture),
        _ => string.Empty,
    };

    private static string Loop(JsonObject o, string key) => Str(o[key]) + " as " + Str(o["as"]);

    private static string Condition(JsonNode? condition) => condition switch
    {
        JsonValue value when value.TryGetValue(out string? text) => text,
        JsonObject raw => Str(raw["raw"]) ?? string.Empty,
        _ => string.Empty,
    };

    /// <summary>The text of a string, a list of inlines (strings and styled text) or of blocks (their first paragraph).</summary>
    private static string Text(JsonNode? content) => content switch
    {
        JsonValue value when value.TryGetValue(out string? text) => text,
        JsonArray items => string.Concat(items.Select(i => i switch
        {
            JsonValue v when v.TryGetValue(out string? t) => t,
            JsonObject o when o["text"] is { } t => Str(t),
            JsonObject o when o["paragraph"] is { } p => Text(p),
            _ => string.Empty,
        })),
        _ => string.Empty,
    };

    /// <summary>A string value, or null for anything else: the outline reads any JSON without checking it.</summary>
    private static string? Str(JsonNode? node) => node is JsonValue value && value.TryGetValue(out string? text) ? text : null;

    private static string Short(string text)
    {
        string line = text.ReplaceLineEndings(" ");
        return line.Length <= LabelLength ? line : line[..LabelLength].TrimEnd() + "…";
    }
}
