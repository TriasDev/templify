// Copyright (c) 2026 TriasDev GmbH & Co. KG
// Licensed under the MIT License. See LICENSE file in the project root for full license information.

namespace TriasDev.Templify.Builder.Json;

/// <summary>The result of <see cref="TemplateJson.Preview"/>: the filled document, its text and what went wrong.</summary>
public sealed class TemplatePreview
{
    internal TemplatePreview(TemplateCheckResult check, byte[]? document, string? text)
    {
        Check = check;
        Document = document;
        Text = text;
    }

    /// <summary>
    /// Gets the problems: the import's and the build's (then there is no document), a fill failure (TB9302), and data
    /// the template reads that the data did not have (TB9301 warnings, the placeholder stays in the text).
    /// </summary>
    public TemplateCheckResult Check { get; }

    /// <summary>Gets the filled document (DOCX or ODT, as the build options say), or null when it could not be made; a host converts it to PDF.</summary>
    public byte[]? Document { get; }

    /// <summary>Gets the filled document's paragraphs, one per line (body, then headers and footers as the format stores them), or null.</summary>
    public string? Text { get; }
}
