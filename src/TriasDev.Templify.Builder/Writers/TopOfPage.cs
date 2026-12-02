// Copyright (c) 2026 TriasDev GmbH & Co. KG
// Licensed under the MIT License. See LICENSE file in the project root for full license information.

using TriasDev.Templify.Builder.Model;

namespace TriasDev.Templify.Builder.Writers;

/// <summary>
/// No space before the content that starts a page after a page break, in ODT (#298 F11). LibreOffice's DOCX import writes
/// a top margin of 0 on the paragraph after a page break (in the body and in headers, not in table cells, where it
/// ignores the break); for an ODT it keeps the space. The ODT writer applies the same rule to the template, before
/// conditionals and loops are flattened: the first paragraph, table or rule after a break, and the first one of every
/// branch of a conditional there. A loop is left alone, since every copy of its body would lose its space; content
/// that only becomes first because filling removed what was before it keeps its space. The model is not changed.
/// </summary>
internal static class TopOfPage
{
    /// <summary>The blocks of the body or a header/footer with the content after each page break at the top of its page.</summary>
    public static List<Block> Apply(IReadOnlyList<Block> blocks)
    {
        // Inside conditionals, components and lists a break can be followed by content as well.
        List<Block> result = blocks.Select(Nested).ToList();
        for (int i = 0; i + 1 < result.Count; i++)
        {
            if (result[i] is PageBreakBlock && First(result[i + 1]) is { } first)
            {
                result[i + 1] = first;
            }
        }

        return result;
    }

    /// <summary>A block whose first content sits at the top of a page; null when nothing changes.</summary>
    private static Block? First(Block block) => block switch
    {
        ParagraphBlock paragraph => paragraph with
        {
            Options = (paragraph.Options ?? new ParagraphOverrides(null, null, null, null)) with { SpaceBefore = Length.Zero },
        },
        TableBlock { SpaceBefore: not null } table => table with { SpaceBefore = null },
        RuleBlock rule when rule.SpaceBefore != Length.Zero => rule with { SpaceBefore = Length.Zero },
        ConditionalBlock conditional => Branches(conditional, FirstOfAll),
        ComponentBlock component => component with { Body = FirstOfAll(component.Body) },
        ListBlock list => list with { Items = FirstOfAll(list.Items) },
        _ => null,
    };

    /// <summary>The blocks with their first block at the top of a page.</summary>
    private static List<Block> FirstOfAll(List<Block> blocks)
    {
        if (blocks.Count == 0 || First(blocks[0]) is not { } first)
        {
            return blocks;
        }

        List<Block> copy = blocks.ToList();
        copy[0] = first;
        return copy;
    }

    /// <summary>Page breaks inside conditionals, components and lists (not loops, not table cells).</summary>
    private static Block Nested(Block block) => block switch
    {
        ConditionalBlock conditional => Branches(conditional, Apply),
        ComponentBlock component => component with { Body = Apply(component.Body) },
        ListBlock list => list with { Items = Apply(list.Items) },
        _ => block,
    };

    /// <summary>A copy of a conditional with every branch and the else part changed (its lists are not shared).</summary>
    private static ConditionalBlock Branches(ConditionalBlock conditional, Func<List<Block>, List<Block>> change)
    {
        ConditionalBlock copy = new ConditionalBlock();
        copy.Branches.AddRange(conditional.Branches.Select(b => new ConditionalBranch(b.Condition, change(b.Body))));
        copy.Else = conditional.Else is { } otherwise ? change(otherwise) : null;
        return copy;
    }
}
