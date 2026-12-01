// Copyright (c) 2026 TriasDev GmbH & Co. KG
// Licensed under the MIT License. See LICENSE file in the project root for full license information.

using System.Text.Json.Nodes;

namespace TriasDev.Templify.Builder.Json;

/// <summary>JSON Pointer (RFC 6901): parsing, escaping and resolving on <see cref="JsonNode"/>.</summary>
internal static class JsonPointer
{
    /// <summary>The reference tokens of a pointer: <c>""</c> is the whole document; otherwise it starts with <c>/</c>.</summary>
    /// <exception cref="ArgumentException">The pointer is malformed.</exception>
    public static IReadOnlyList<string> Parse(string pointer)
    {
        ArgumentNullException.ThrowIfNull(pointer);
        if (pointer.Length == 0)
        {
            return [];
        }

        if (pointer[0] != '/')
        {
            throw new ArgumentException($"'{pointer}' is not a JSON pointer: it starts with '/' (or is empty for the whole document).", nameof(pointer));
        }

        return pointer[1..].Split('/').Select(token => Unescape(token, pointer)).ToList();
    }

    /// <summary>Escapes one reference token: <c>~</c> as <c>~0</c>, <c>/</c> as <c>~1</c>.</summary>
    public static string Escape(string token) => token.Replace("~", "~0", StringComparison.Ordinal).Replace("/", "~1", StringComparison.Ordinal);

    /// <summary>The node a pointer names.</summary>
    /// <exception cref="ArgumentException">The pointer is malformed or names nothing.</exception>
    public static JsonNode? Resolve(JsonNode? root, string pointer)
    {
        JsonNode? node = root;
        string at = string.Empty;
        foreach (string token in Parse(pointer))
        {
            node = Child(node, token, at, pointer);
            at += "/" + Escape(token);
        }

        return node;
    }

    /// <summary>A child of an object (by name) or array (by index); <paramref name="at"/> is the parent's pointer.</summary>
    public static JsonNode? Child(JsonNode? parent, string token, string at, string pointer) => parent switch
    {
        JsonObject o when o.TryGetPropertyValue(token, out JsonNode? value) => value,
        JsonObject => throw new ArgumentException($"'{pointer}': the object at '{Show(at)}' has no member '{token}'.", nameof(pointer)),
        JsonArray a when Index(token, a.Count, allowEnd: false, pointer) is int i => a[i],
        _ => throw new ArgumentException($"'{pointer}': the value at '{Show(at)}' is not an object or array, so it has no '{token}'.", nameof(pointer)),
    };

    /// <summary>An array index token: digits without a leading zero, below <paramref name="count"/> (or equal, with <c>-</c>, when appending).</summary>
    public static int Index(string token, int count, bool allowEnd, string pointer)
    {
        if (allowEnd && token == "-")
        {
            return count;
        }

        bool digits = token.Length > 0 && token.All(char.IsAsciiDigit) && (token.Length == 1 || token[0] != '0');
        if (!digits || !int.TryParse(token, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int index))
        {
            throw new ArgumentException($"'{pointer}': '{token}' is not an array index.", nameof(pointer));
        }

        if (index > count || (index == count && !allowEnd))
        {
            throw new ArgumentException($"'{pointer}': index {index} is past the end of an array of {count}.", nameof(pointer));
        }

        return index;
    }

    private static string Show(string at) => at.Length == 0 ? "(root)" : at;

    private static string Unescape(string token, string pointer)
    {
        for (int i = 0; i < token.Length; i++)
        {
            if (token[i] == '~' && (i + 1 >= token.Length || token[i + 1] is not ('0' or '1')))
            {
                throw new ArgumentException($"'{pointer}' is not a JSON pointer: '~' is followed by 0 or 1.", nameof(pointer));
            }
        }

        return token.Replace("~1", "/", StringComparison.Ordinal).Replace("~0", "~", StringComparison.Ordinal);
    }
}
