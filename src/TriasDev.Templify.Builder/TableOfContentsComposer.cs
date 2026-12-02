// Copyright (c) 2026 TriasDev GmbH & Co. KG
// Licensed under the MIT License. See LICENSE file in the project root for full license information.

namespace TriasDev.Templify.Builder;

/// <summary>
/// The look of a table of contents' entries: a paragraph style per level. DOCX keeps entry styles for the whole document
/// (Word's "toc 1" … "toc 9"), so every table of contents in a template uses the same style for a level.
/// </summary>
public sealed class TableOfContentsComposer
{
    private readonly int _maxLevel;

    internal TableOfContentsComposer(int maxLevel)
    {
        _maxLevel = maxLevel;
    }

    /// <summary>Gets the entry styles set so far, by level.</summary>
    internal SortedDictionary<int, ParagraphStyleKey> Levels { get; } = new SortedDictionary<int, ParagraphStyleKey>();

    /// <summary>Sets the paragraph style of the entries of one level.</summary>
    /// <param name="level">The level, 1 to the table's deepest level.</param>
    /// <param name="style">
    /// The entry style; the style sheet must define it, and it must not be a heading (an outline level would list the
    /// entries themselves).
    /// </param>
    /// <returns>This composer.</returns>
    public TableOfContentsComposer Level(int level, ParagraphStyleKey style)
    {
        ArgumentNullException.ThrowIfNull(style);
        if (level < 1 || level > _maxLevel)
        {
            throw new ArgumentOutOfRangeException(nameof(level), level, $"The level is between 1 and the deepest level listed ({_maxLevel}).");
        }

        Levels[level] = style;
        return this;
    }
}
