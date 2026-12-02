// Copyright (c) 2026 TriasDev GmbH & Co. KG
// Licensed under the MIT License. See LICENSE file in the project root for full license information.

using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using TriasDev.Templify.Builder.Model;

namespace TriasDev.Templify.Builder;

/// <summary>How a template uses a data path.</summary>
public enum ContractUsage
{
    /// <summary>The value is printed: <c>{{path}}</c>.</summary>
    Value = 0,

    /// <summary>The path is a collection a loop runs over: <c>{{#foreach x in path}}</c>.</summary>
    Collection = 1,

    /// <summary>The value is tested in a condition: <c>{{#if path …}}</c>.</summary>
    Condition = 2,
}

/// <summary>One data path a template uses, in canonical form.</summary>
/// <param name="Path">
/// The canonical path: from the data's root, with <c>[]</c> for "every item of a collection", for example
/// <c>order.lines[].description</c>. Loop variable names do not appear in it.
/// </param>
/// <param name="Usage">How the template uses the path.</param>
public sealed record ContractEntry(string Path, ContractUsage Usage);

/// <summary>
/// The data a template needs: every path it prints, tests or loops over, in canonical form. Built with the template
/// (<see cref="GeneratedTemplate.Contract"/>).
/// </summary>
/// <remarks>
/// <para>
/// The <see cref="Hash"/> depends only on the entries, not on the language, the format or the theme, so it is the
/// same for every build of a definition that reads the same data, which makes it a cheap parity check between
/// languages.
/// </para>
/// <para>
/// <see cref="CreateWitness"/> builds data in which every path exists. Validating an uploaded copy of a template
/// against it (<c>TemplateProcessor.ValidateTemplate(stream, witness)</c>) reports the paths the copy uses that
/// the current data no longer provides.
/// </para>
/// </remarks>
public sealed class DataContract
{
    private const int JsonVersion = 1;

    internal DataContract(IEnumerable<ContractEntry> entries)
    {
        Entries = entries
            .Distinct()
            .OrderBy(e => e.Path, StringComparer.Ordinal)
            .ThenBy(e => e.Usage)
            .ToList();
        Hash = ComputeHash(Entries);
    }

    /// <summary>Gets the entries, sorted by path (ordinal) and usage.</summary>
    public IReadOnlyList<ContractEntry> Entries { get; }

    /// <summary>Gets the SHA-256 of the entries as lower-case hex.</summary>
    public string Hash { get; }

    /// <summary>Reads a contract written by <see cref="ToJson"/>.</summary>
    /// <param name="json">The JSON.</param>
    /// <returns>The contract.</returns>
    /// <exception cref="FormatException">The JSON is not a data contract.</exception>
    public static DataContract FromJson(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        try
        {
            JsonNode? root = JsonNode.Parse(json);
            if (root?["version"]?.GetValue<int>() != JsonVersion || root["entries"] is not JsonArray entries)
            {
                throw new FormatException($"Not a data contract of version {JsonVersion}.");
            }

            List<ContractEntry> result = new List<ContractEntry>();
            foreach (JsonNode? entry in entries)
            {
                string path = entry?["path"]?.GetValue<string>() ?? throw new FormatException("An entry has no path.");
                string usage = entry["usage"]?.GetValue<string>() ?? throw new FormatException("An entry has no usage.");
                if (path.Length == 0 || !Enum.TryParse(usage, ignoreCase: true, out ContractUsage parsed) || !Enum.IsDefined(parsed))
                {
                    throw new FormatException($"Invalid entry: '{path}' ({usage}).");
                }

                result.Add(new ContractEntry(path, parsed));
            }

            return new DataContract(result);
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException)
        {
            throw new FormatException("Not a data contract: " + exception.Message, exception);
        }
    }

    /// <summary>Writes the contract as JSON: a version, the hash and the entries.</summary>
    /// <returns>The JSON, indented.</returns>
    public string ToJson()
    {
        JsonObject root = new JsonObject
        {
            ["version"] = JsonVersion,
            ["hash"] = Hash,
            ["entries"] = new JsonArray(Entries
                .Select(e => (JsonNode)new JsonObject { ["path"] = e.Path, ["usage"] = e.Usage.ToString().ToLowerInvariant() })
                .ToArray()),
        };
        return root.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
    }

    /// <summary>
    /// Builds data in which every path of the contract exists: each collection holds one item, with the shape of all its
    /// uses, which every index reads (<c>items[2]</c> is that item too); each value is the text <c>"x"</c>. A loop over
    /// it runs once.
    /// </summary>
    /// <returns>The data, as nested dictionaries and lists.</returns>
    public IReadOnlyDictionary<string, object?> CreateWitness()
    {
        WitnessNode root = new WitnessNode();
        foreach (ContractEntry entry in Entries)
        {
            WitnessNode node = root;
            foreach (string segment in entry.Path.Split('.'))
            {
                int bracket = segment.IndexOf('[', StringComparison.Ordinal);
                if (bracket < 0)
                {
                    node = node.Child(segment);
                    continue;
                }

                // items[] (every item) or items[2] (one item): the same item shape, at least index + 1 items.
                string index = segment[(bracket + 1)..^1];
                node = node.Child(segment[..bracket]).Item(index.Length == 0 || !int.TryParse(index, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int at) ? 1 : Math.Min(at, int.MaxValue - 1) + 1);
            }

            if (entry.Usage == ContractUsage.Collection)
            {
                node.Item();
            }
        }

        return root.ToData() as IReadOnlyDictionary<string, object?> ?? new Dictionary<string, object?>(StringComparer.Ordinal);
    }

    private static string ComputeHash(IEnumerable<ContractEntry> entries)
    {
        StringBuilder text = new StringBuilder();
        foreach (ContractEntry entry in entries)
        {
            text.Append(entry.Usage.ToString().ToLowerInvariant()).Append(' ').Append(entry.Path).Append('\n');
        }

        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString())));
    }

    /// <summary>
    /// Collects the contract of a composed body: values, conditions and loop collections, with loop variables
    /// resolved to canonical paths.
    /// </summary>
    internal static DataContract Collect(IEnumerable<Block> body)
    {
        List<ContractEntry> entries = new List<ContractEntry>();
        Walk(body, entries);
        return new DataContract(entries);
    }

    private static void Walk(IEnumerable<Block> blocks, List<ContractEntry> entries)
    {
        foreach (Block block in blocks)
        {
            switch (block)
            {
                case ParagraphBlock paragraph:
                    foreach (Inline inline in InlineConditional.Descendants(paragraph.Inlines))
                    {
                        switch (inline)
                        {
                            case ValueInline value:
                                Add(entries, value.Path, ContractUsage.Value);
                                break;
                            case InlineConditional conditional:
                                foreach (TemplatePath path in conditional.Branches.SelectMany(b => b.Condition.Paths))
                                {
                                    Add(entries, path, ContractUsage.Condition);
                                }

                                break;
                            case ExpressionInline expression:
                                foreach (TemplatePath path in expression.Condition.Paths)
                                {
                                    Add(entries, path, ContractUsage.Condition);
                                }

                                break;
                        }
                    }

                    break;

                case ConditionalBlock conditional:
                    foreach (ConditionalBranch branch in conditional.Branches)
                    {
                        foreach (TemplatePath path in branch.Condition.Paths)
                        {
                            Add(entries, path, ContractUsage.Condition);
                        }

                        Walk(branch.Body, entries);
                    }

                    if (conditional.Else is { } otherwise)
                    {
                        Walk(otherwise, entries);
                    }

                    break;

                case LoopBlock loop:
                    Add(entries, loop.Collection, ContractUsage.Collection);
                    Walk(loop.Body, entries);
                    break;

                case ComponentBlock component:
                    Walk(component.Body, entries);
                    break;

                case ListBlock list:
                    Walk(list.Items, entries);
                    break;

                case RawXmlBlock raw:
                    foreach (TemplatePath path in raw.Raw.Uses)
                    {
                        Add(entries, path, ContractUsage.Value);
                    }

                    break;

                case TableBlock table:
                    WalkRows(table.Rows, entries);
                    break;
            }
        }
    }

    private static void WalkRows(IEnumerable<TableRowItem> items, List<ContractEntry> entries)
    {
        foreach (TableRowItem item in items)
        {
            switch (item)
            {
                case TableRowModel row:
                    foreach (TableCellModel cell in row.Cells)
                    {
                        Walk(cell.Content, entries);
                    }

                    break;

                case TableRowLoop loop:
                    Add(entries, loop.Collection, ContractUsage.Collection);
                    WalkRows(loop.Rows, entries);
                    break;

                case TableRowConditional conditional:
                    foreach ((Condition condition, List<TableRowItem> rows) in conditional.Branches)
                    {
                        foreach (TemplatePath path in condition.Paths)
                        {
                            Add(entries, path, ContractUsage.Condition);
                        }

                        WalkRows(rows, entries);
                    }

                    WalkRows(conditional.Else ?? [], entries);
                    break;
            }
        }
    }

    private static void Add(List<ContractEntry> entries, TemplatePath path, ContractUsage usage)
    {
        if (!path.IsRoot && !path.IsMetadata)
        {
            entries.Add(new ContractEntry(Canonical(path), usage));
        }
    }

    /// <summary><c>line.description</c> in a loop over <c>order.lines</c> → <c>order.lines[].description</c>.</summary>
    internal static string Canonical(TemplatePath path)
    {
        if (path.Scope is not { } scope)
        {
            return path.ToString();
        }

        string text = path.ToString();
        string rest = text.Length > scope.ItemName.Length ? text[scope.ItemName.Length..] : string.Empty;
        return Canonical(scope.Collection) + "[]" + rest;
    }

    /// <summary>A node of the witness tree: a dictionary, a one-item list, or a leaf.</summary>
    private sealed class WitnessNode
    {
        private readonly Dictionary<string, WitnessNode> _children = new Dictionary<string, WitnessNode>(StringComparer.Ordinal);
        private WitnessNode? _item;
        private int _count;

        public WitnessNode Child(string name)
        {
            if (!_children.TryGetValue(name, out WitnessNode? child))
            {
                child = new WitnessNode();
                _children[name] = child;
            }

            return child;
        }

        public WitnessNode Item(int count = 1)
        {
            _count = Math.Max(_count, count);
            return _item ??= new WitnessNode();
        }

        public object? ToData()
        {
            if (_item != null)
            {
                // One shared item, however high the index (#302): building each anew grows as count^depth.
                return new WitnessList(_item.ToData(), _count);
            }

            if (_children.Count > 0)
            {
                return _children.ToDictionary(c => c.Key, c => c.Value.ToData(), StringComparer.Ordinal);
            }

            return "x";
        }
    }
}
