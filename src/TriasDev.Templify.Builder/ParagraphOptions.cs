// Copyright (c) 2026 TriasDev GmbH & Co. KG
// Licensed under the MIT License. See LICENSE file in the project root for full license information.

using TriasDev.Templify.Builder.Model;

namespace TriasDev.Templify.Builder;

/// <summary>
/// Layout options of one paragraph: space before and after, keep with next, keep lines together. They are written as the
/// paragraph's own properties on top of its named style (a visible override in Word and LibreOffice); text formatting,
/// alignment and indents come from styles only. Valid only inside the lambda it is passed to.
/// </summary>
public sealed class ParagraphOptions
{
    private Length? _spaceBefore;
    private Length? _spaceAfter;
    private bool? _keepWithNext;
    private bool? _keepLinesTogether;

    internal ParagraphOptions()
    {
    }

    /// <summary>Sets the space above the paragraph.</summary>
    /// <param name="space">The space; not negative.</param>
    /// <returns>These options.</returns>
    public ParagraphOptions SpaceBefore(Length space)
    {
        _spaceBefore = StyleRanges.NotNegative(space, nameof(space));
        return this;
    }

    /// <summary>Sets the space below the paragraph.</summary>
    /// <param name="space">The space; not negative.</param>
    /// <returns>These options.</returns>
    public ParagraphOptions SpaceAfter(Length space)
    {
        _spaceAfter = StyleRanges.NotNegative(space, nameof(space));
        return this;
    }

    /// <summary>Keeps the paragraph on the same page as the next one.</summary>
    /// <param name="value">Whether to keep it with the next paragraph.</param>
    /// <returns>These options.</returns>
    public ParagraphOptions KeepWithNext(bool value = true)
    {
        _keepWithNext = value;
        return this;
    }

    /// <summary>Keeps the paragraph's lines on one page.</summary>
    /// <param name="value">Whether to keep its lines together.</param>
    /// <returns>These options.</returns>
    public ParagraphOptions KeepLinesTogether(bool value = true)
    {
        _keepLinesTogether = value;
        return this;
    }

    /// <summary>Runs the options lambda; null when it set nothing.</summary>
    internal static ParagraphOverrides? Compose(Action<ParagraphOptions> options)
    {
        ArgumentNullException.ThrowIfNull(options);
        ParagraphOptions composer = new ParagraphOptions();
        options(composer);
        ParagraphOverrides result = new ParagraphOverrides(composer._spaceBefore, composer._spaceAfter, composer._keepWithNext, composer._keepLinesTogether);
        return result.IsEmpty ? null : result;
    }
}
