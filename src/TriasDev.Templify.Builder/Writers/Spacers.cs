// Copyright (c) 2026 TriasDev GmbH & Co. KG
// Licensed under the MIT License. See LICENSE file in the project root for full license information.

using TriasDev.Templify.Builder.Model;

namespace TriasDev.Templify.Builder.Writers;

/// <summary>
/// Spacer paragraphs (style "Template Spacer", 1 pt) keep containers well-formed once Templify removes the marker
/// paragraphs: a table cell must still end with a paragraph — LibreOffice drops the borders and padding of a table whose
/// cell ends with a table — and a table must not touch the next one, which Word and LibreOffice would merge. A writer
/// detail: spacers are not in the model, so definitions, JSON and the data contract do not see them.
/// </summary>
internal static class Spacers
{
    /// <summary>The spacer paragraph.</summary>
    public static ParagraphBlock Paragraph { get; } = new ParagraphBlock([], BuilderStyles.TemplateSpacer);

    /// <summary>After a table (or raw block) that a marker follows: once the marker is gone, the next table would touch it.</summary>
    public static bool After(Block current, Block? next, Func<RawXmlBlock, bool> rawIsParagraph) =>
        (current is TableBlock || (current is RawXmlBlock raw && !rawIsParagraph(raw))) && next is MarkerBlock;

    /// <summary>
    /// At the end of a cell that could otherwise end with a table or be empty once Templify removed markers and branches.
    /// A table that a marker follows already has a spacer after it (<see cref="After"/>), so the cell can end with a
    /// table only when one is written last; a second spacer would stack on the first (#296 F13).
    /// </summary>
    public static bool AtCellEnd(IReadOnlyList<Block> blocks, Func<RawXmlBlock, bool> rawIsParagraph) =>
        blocks.Count > 0 && (BlockFlattener.Flatten(blocks).LastOrDefault() is { } last && IsTable(last, rawIsParagraph) || MayBeEmpty(blocks));

    /// <summary>
    /// Whether filling may remove everything: every block is a loop (it may be empty), a conditional that may keep
    /// nothing, or a component or list made of such blocks.
    /// </summary>
    public static bool MayBeEmpty(IReadOnlyList<Block> blocks) => blocks.All(block => block switch
    {
        LoopBlock => true,
        ConditionalBlock conditional => conditional.Else is not { } otherwise
            || MayBeEmpty(otherwise)
            || conditional.Branches.Any(b => MayBeEmpty(b.Body)),
        ComponentBlock component => MayBeEmpty(component.Body),
        ListBlock list => MayBeEmpty(list.Items),
        _ => false,
    });

    /// <summary>A table, or a raw block that is one (only its writer knows: it renders it once).</summary>
    private static bool IsTable(Block block, Func<RawXmlBlock, bool> rawIsParagraph) =>
        block is TableBlock || (block is RawXmlBlock raw && !rawIsParagraph(raw));

    /// <summary>Without a writer a raw block may be a table: the conservative answer (used to decide on the style).</summary>
    private static bool MayBeTable(RawXmlBlock raw) => false;

    /// <summary>Whether any spacer is written for these parts: the style sheet then needs the spacer style.</summary>
    public static bool Used(IEnumerable<IReadOnlyList<Block>> parts)
    {
        foreach (IReadOnlyList<Block> part in parts)
        {
            if (Touches(part))
            {
                return true;
            }

            foreach (TableBlock table in BlockTree.All(part).OfType<TableBlock>())
            {
                if (table.AllRows().SelectMany(r => r.Cells).Any(cell => AtCellEnd(cell.Content, MayBeTable) || Touches(cell.Content)))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static bool Touches(IReadOnlyList<Block> blocks)
    {
        List<Block> flattened = BlockFlattener.Flatten(blocks).ToList();
        return flattened.Where((block, i) => After(block, i + 1 < flattened.Count ? flattened[i + 1] : null, MayBeTable)).Any();
    }
}
