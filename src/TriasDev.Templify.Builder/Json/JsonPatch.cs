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

/// <summary>
/// JSON Patch (RFC 6902) on <see cref="JsonNode"/>: add, remove, replace, move, copy, test. A patch comes from outside
/// (an agent), so it is bounded (#302): at most <see cref="MaximumOperations"/> operations, a document that stays within
/// a size (estimated per operation, so a copy cannot double it unseen) and within <see cref="MaximumDepth"/> levels, and
/// no copy or move into its own source.
/// </summary>
internal static class JsonPatch
{
    /// <summary>The most operations one patch may have.</summary>
    public const int MaximumOperations = 1000;

    /// <summary>The most nested levels a patched document may have (as System.Text.Json reads by default).</summary>
    public const int MaximumDepth = 64;

    /// <summary>How a patched definition is written: compact, non-ASCII text unescaped.</summary>
    public static readonly JsonSerializerOptions Compact = new JsonSerializerOptions
    {
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>Applies the operations to a copy of <paramref name="document"/>; all or none.</summary>
    /// <param name="document">The document.</param>
    /// <param name="patch">The patch: a JSON array of operations.</param>
    /// <param name="length">The document's length as stored, in characters.</param>
    /// <param name="maximumLength">The most characters the patched document may have.</param>
    /// <exception cref="JsonPatchException">An operation is malformed, cannot be applied or exceeds a limit; the input is unchanged.</exception>
    public static JsonNode? Apply(JsonNode? document, string patch, long length = 0, long maximumLength = long.MaxValue)
    {
        if (patch.Length > maximumLength)
        {
            throw new JsonPatchException(-1, $"The patch has {patch.Length} characters; at most {maximumLength} are accepted (TemplateJsonImportOptions.MaximumLength).");
        }

        JsonArray operations;
        try
        {
            operations = JsonNode.Parse(patch) as JsonArray ?? throw new JsonPatchException(-1, "A JSON Patch is an array of operations: [ { \"op\": \"replace\", \"path\": \"/content/0/paragraph\", \"value\": \"…\" } ].");
        }
        catch (JsonException exception)
        {
            throw new JsonPatchException(-1, "The patch is not JSON: " + exception.Message);
        }

        if (operations.Count > MaximumOperations)
        {
            throw new JsonPatchException(MaximumOperations, $"Operation {MaximumOperations}: a patch has at most {MaximumOperations} operations; send the rest in another patch.");
        }

        JsonNode? root = document?.DeepClone();
        Budget budget = new Budget(length, maximumLength);
        for (int i = 0; i < operations.Count; i++)
        {
            try
            {
                root = Operation(root, operations[i] as JsonObject ?? throw new ArgumentException("An operation is an object with \"op\" and \"path\"."), budget);
            }
            catch (Exception exception) when (exception is ArgumentException or InvalidOperationException)
            {
                // InvalidOperationException: a string System.Text.Json cannot write (a lone surrogate).
                throw new JsonPatchException(i, $"Operation {i}: {exception.Message}");
            }
        }

        return root;
    }

    private static JsonNode? Operation(JsonNode? root, JsonObject operation, Budget budget)
    {
        string op = Member(operation, "op");
        string path = Member(operation, "path");
        switch (op)
        {
            case "add":
                return Add(root, path, Value(operation), budget);
            case "remove":
                budget.Remove(JsonPointer.Resolve(root, path));
                Remove(root, path);
                return root;
            case "replace":
                JsonNode? old = JsonPointer.Resolve(root, path);
                if (path.Length == 0)
                {
                    budget.Remove(old);
                    return budget.Insert(path, Value(operation));
                }

                budget.Remove(old);
                Remove(root, path);
                return Add(root, path, Value(operation), budget);
            case "move":
                string from = Member(operation, "from");
                IntoItself(from, path, "moved");
                if (from == path)
                {
                    JsonPointer.Resolve(root, from);
                    return root;
                }

                // Detached, not cloned: a move neither copies nor changes the length.
                JsonNode? moved = JsonPointer.Resolve(root, from);
                Remove(root, from);
                return Add(root, path, moved, budget, JsonPointer.Parse(from).Count, charge: false);
            case "copy":
                string source = Member(operation, "from");
                IntoItself(source, path, "copied");
                return Add(root, path, JsonPointer.Resolve(root, source)?.DeepClone(), budget, JsonPointer.Parse(source).Count);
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

    private static void IntoItself(string from, string path, string verb)
    {
        if (path.StartsWith(from + "/", StringComparison.Ordinal))
        {
            throw new ArgumentException($"'{from}' cannot be {verb} into itself ('{path}').");
        }
    }

    // sourceDepth: for a node taken from the document, how many levels down it was; charge: whether the value adds to
    // the length (not for a move).
    private static JsonNode? Add(JsonNode? root, string path, JsonNode? value, Budget budget, int? sourceDepth = null, bool charge = true)
    {
        IReadOnlyList<string> tokens = JsonPointer.Parse(path);
        value = budget.Insert(path, value, tokens.Count, sourceDepth, charge);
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
    /// <summary>
    /// The patched document's length (as <see cref="Compact"/> writes it), its depth limit, and the work a patch may
    /// cause: serialising and walking nodes costs at most <see cref="WorkFactor"/> times the length limit, so a patch
    /// that copies and removes a large part again and again stops early.
    /// </summary>
    private sealed class Budget(long length, long maximum)
    {
        private const long WorkFactor = 16;

        private readonly long _maximumWork = maximum > long.MaxValue / WorkFactor ? long.MaxValue : maximum * WorkFactor;
        private long _length = length;
        private long _work;

        /// <summary>Counts a value placed at <paramref name="path"/> (<paramref name="depth"/> levels down), or refuses it.</summary>
        public JsonNode? Insert(string path, JsonNode? value, int depth = 0, int? sourceDepth = null, bool charge = true)
        {
            // The document is never deeper than the limit, so a node taken from it at least as deep fits anywhere higher.
            if (!(sourceDepth >= depth) && depth + Depth(value) > MaximumDepth)
            {
                throw new ArgumentException($"the document would be deeper than {MaximumDepth} levels at '{path}'.");
            }

            if (charge)
            {
                _length += Length(value);
                if (_length > maximum)
                {
                    throw new ArgumentException($"the definition would be longer than {maximum} characters (TemplateJsonImportOptions.MaximumLength).");
                }
            }

            return value;
        }

        public void Remove(JsonNode? value) => _length -= Length(value);

        private void Work(long amount)
        {
            _work += amount;
            if (_work > _maximumWork)
            {
                throw new ArgumentException("the patch copies or removes too much in total; send smaller patches.");
            }
        }

        private long Length(JsonNode? value)
        {
            long length = value is null ? 4 : value.ToJsonString(Compact).Length;
            Work(length);
            return length;
        }

        /// <summary>The nesting depth of a value: 0 for a scalar, 1 for an empty array or object (iterative).</summary>
        private int Depth(JsonNode? value)
        {
            int deepest = 0;
            Stack<(JsonNode Node, int Depth)> pending = new Stack<(JsonNode, int)>();
            if (value is JsonObject or JsonArray)
            {
                pending.Push((value, 1));
            }

            while (pending.Count > 0)
            {
                (JsonNode node, int depth) = pending.Pop();
                Work(1);
                deepest = Math.Max(deepest, depth);
                IEnumerable<JsonNode?> children = node is JsonObject o ? o.Select(p => p.Value) : node.AsArray();
                foreach (JsonNode? child in children)
                {
                    if (child is JsonObject or JsonArray)
                    {
                        pending.Push((child, depth + 1));
                    }
                }
            }

            return deepest;
        }
    }
}
