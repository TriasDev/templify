// Copyright (c) 2026 TriasDev GmbH & Co. KG
// Licensed under the MIT License. See LICENSE file in the project root for full license information.

using System.Text.Json;
using System.Text.Json.Nodes;

namespace TriasDev.Templify.Builder.Json;

/// <summary>A JSON Patch operation that cannot be applied; <see cref="Index"/> is its position in the patch.</summary>
internal sealed class JsonPatchException(int index, string message) : Exception(message)
{
    public int Index { get; } = index;
}

/// <summary>JSON Patch (RFC 6902) on <see cref="JsonNode"/>: add, remove, replace, move, copy, test.</summary>
internal static class JsonPatch
{
    /// <summary>Applies the operations to a copy of <paramref name="document"/>; all or none.</summary>
    /// <exception cref="JsonPatchException">An operation is malformed or cannot be applied; the input is unchanged.</exception>
    public static JsonNode? Apply(JsonNode? document, string patch)
    {
        JsonArray operations;
        try
        {
            operations = JsonNode.Parse(patch) as JsonArray ?? throw new JsonPatchException(-1, "A JSON Patch is an array of operations: [ { \"op\": \"replace\", \"path\": \"/content/0/paragraph\", \"value\": \"…\" } ].");
        }
        catch (JsonException exception)
        {
            throw new JsonPatchException(-1, "The patch is not JSON: " + exception.Message);
        }

        JsonNode? root = document?.DeepClone();
        for (int i = 0; i < operations.Count; i++)
        {
            try
            {
                root = Operation(root, operations[i] as JsonObject ?? throw new ArgumentException("An operation is an object with \"op\" and \"path\"."));
            }
            catch (ArgumentException exception)
            {
                throw new JsonPatchException(i, $"Operation {i}: {exception.Message}");
            }
        }

        return root;
    }

    private static JsonNode? Operation(JsonNode? root, JsonObject operation)
    {
        string op = Member(operation, "op");
        string path = Member(operation, "path");
        switch (op)
        {
            case "add":
                return Add(root, path, Value(operation));
            case "remove":
                Remove(root, path);
                return root;
            case "replace":
                JsonPointer.Resolve(root, path);
                if (path.Length == 0)
                {
                    return Value(operation);
                }

                Remove(root, path);
                return Add(root, path, Value(operation));
            case "move":
                string from = Member(operation, "from");
                if (path.StartsWith(from + "/", StringComparison.Ordinal))
                {
                    throw new ArgumentException($"'{from}' cannot be moved into itself ('{path}').");
                }

                if (from == path)
                {
                    JsonPointer.Resolve(root, from);
                    return root;
                }

                JsonNode? moved = JsonPointer.Resolve(root, from)?.DeepClone();
                Remove(root, from);
                return Add(root, path, moved);
            case "copy":
                return Add(root, path, JsonPointer.Resolve(root, Member(operation, "from"))?.DeepClone());
            case "test":
                if (!JsonNode.DeepEquals(JsonPointer.Resolve(root, path), Value(operation)))
                {
                    throw new ArgumentException($"the value at '{path}' is not the expected one.");
                }

                return root;
            default:
                throw new ArgumentException($"'{op}' is not an operation (add, remove, replace, move, copy, test).");
        }
    }

    private static JsonNode? Add(JsonNode? root, string path, JsonNode? value)
    {
        IReadOnlyList<string> tokens = JsonPointer.Parse(path);
        if (tokens.Count == 0)
        {
            return value;
        }

        JsonNode? parent = Parent(root, tokens);
        string last = tokens[^1];
        switch (parent)
        {
            case JsonObject o:
                o[last] = value;
                break;
            case JsonArray a:
                a.Insert(JsonPointer.Index(last, a.Count, allowEnd: true, path), value);
                break;
            default:
                throw new ArgumentException($"'{path}': the parent is not an object or array.");
        }

        return root;
    }

    private static void Remove(JsonNode? root, string path)
    {
        IReadOnlyList<string> tokens = JsonPointer.Parse(path);
        if (tokens.Count == 0)
        {
            throw new ArgumentException("The whole document cannot be removed.");
        }

        JsonNode? parent = Parent(root, tokens);
        string last = tokens[^1];
        switch (parent)
        {
            case JsonObject o when o.ContainsKey(last):
                o.Remove(last);
                break;
            case JsonObject:
                throw new ArgumentException($"'{path}' names nothing.");
            case JsonArray a:
                a.RemoveAt(JsonPointer.Index(last, a.Count, allowEnd: false, path));
                break;
            default:
                throw new ArgumentException($"'{path}': the parent is not an object or array.");
        }
    }

    /// <summary>The node that holds the last token.</summary>
    private static JsonNode? Parent(JsonNode? root, IReadOnlyList<string> tokens)
    {
        string parent = string.Concat(tokens.Take(tokens.Count - 1).Select(t => "/" + JsonPointer.Escape(t)));
        return JsonPointer.Resolve(root, parent);
    }

    private static string Member(JsonObject operation, string name) =>
        operation[name] is JsonValue value && value.TryGetValue(out string? text)
            ? text
            : throw new ArgumentException($"\"{name}\" is missing or not a string.");

    private static JsonNode? Value(JsonObject operation) =>
        operation.TryGetPropertyValue("value", out JsonNode? value) ? value?.DeepClone() : throw new ArgumentException("\"value\" is missing.");
}
