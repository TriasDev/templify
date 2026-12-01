// Copyright (c) 2026 TriasDev GmbH & Co. KG
// Licensed under the MIT License. See LICENSE file in the project root for full license information.

namespace TriasDev.Templify.Builder.Json;

/// <summary>One entry of a definition's outline (<see cref="TemplateJson.Outline"/>).</summary>
public sealed class TemplateJsonNode
{
    internal TemplateJsonNode(string pointer, string kind, string label, int depth)
    {
        Pointer = pointer;
        Kind = kind;
        Label = label;
        Depth = depth;
    }

    /// <summary>Gets the JSON pointer of the block, row, cell, item or branch.</summary>
    public string Pointer { get; }

    /// <summary>
    /// Gets the construct: paragraph, pageBreak, spacer, section, if, elseIf, forEach, component, list, item, box, table,
    /// headerRow, row, forEachRow, rowsIf, cell, rule, toc or raw. A then or else part is not an entry of its own: its
    /// blocks follow with their pointers.
    /// </summary>
    public string Kind { get; }

    /// <summary>Gets a short summary: a section's name, a paragraph's style and text, a condition, a loop, a row's columns and cells.</summary>
    public string Label { get; }

    /// <summary>Gets how deep it sits: 0 for the content's and the page parts' own blocks.</summary>
    public int Depth { get; }

    /// <inheritdoc/>
    public override string ToString() => $"{Pointer} [{Kind}] {Label}";
}
