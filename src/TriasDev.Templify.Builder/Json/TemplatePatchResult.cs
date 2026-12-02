// Copyright (c) 2026 TriasDev GmbH & Co. KG
// Licensed under the MIT License. See LICENSE file in the project root for full license information.

namespace TriasDev.Templify.Builder.Json;

/// <summary>The result of <see cref="TemplateJson.Patch"/>: the changed definition and its check.</summary>
public sealed class TemplatePatchResult
{
    internal TemplatePatchResult(bool applied, string json, TemplateCheckResult check)
    {
        Applied = applied;
        Json = json;
        Check = check;
    }

    /// <summary>
    /// Gets a value indicating whether the patch could be applied. When it could not (a malformed operation, a missing
    /// path, a failed test), nothing changed: <see cref="Json"/> is the input and <see cref="Check"/> has one TB9207
    /// problem located at the operation (<c>/1</c> is the second).
    /// </summary>
    public bool Applied { get; }

    /// <summary>Gets the definition after the patch (indented), or the input when it was not applied.</summary>
    public string Json { get; }

    /// <summary>Gets the check of the patched definition, as <see cref="TemplateInspector.CheckDefinition"/> gives it; save it only when it is Ok.</summary>
    public TemplateCheckResult Check { get; }
}
