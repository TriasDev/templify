// Copyright (c) 2026 TriasDev GmbH & Co. KG
// Licensed under the MIT License. See LICENSE file in the project root for full license information.

namespace TriasDev.Templify.Builder.Json;

/// <summary>One entry of a definition's outline (<see cref="TemplateJson.Outline"/>).</summary>
/// <param name="Pointer">The JSON pointer of the block, row, cell or item.</param>
/// <param name="Kind">The construct: paragraph, section, if, elseIf, else, forEach, table, row, forEachRow, rowsIf, cell, list, item, box, component, …</param>
/// <param name="Label">A short summary: a section's name, a paragraph's style and text, a condition, a loop's collection.</param>
/// <param name="Depth">How deep it sits: 0 for the content's and the page parts' own blocks.</param>
public sealed record TemplateJsonNode(string Pointer, string Kind, string Label, int Depth);
