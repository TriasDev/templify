// Copyright (c) 2026 TriasDev GmbH & Co. KG
// Licensed under the MIT License. See LICENSE file in the project root for full license information.

using System.Globalization;

using System.Text.Json.Nodes;

namespace TriasDev.Templify.Builder.Json;

/// <summary>
/// Template definitions as JSON: export a definition written in C#, and import a JSON definition as an
/// <see cref="ITemplateDefinition"/> that builds like any other.
/// </summary>
public static class TemplateJson
{
    /// <summary>
    /// Exports a definition: it is composed and checked as for a build (same errors), then written as JSON. Texts from
    /// <see cref="TemplateBuildOptions.Texts"/> are written as <c>[[key]]</c>, so the JSON serves every language; the
    /// language and format of <paramref name="options"/> do not matter.
    /// </summary>
    /// <param name="definition">The definition.</param>
    /// <param name="options">The options to compose with.</param>
    /// <returns>The JSON and its assets.</returns>
    /// <exception cref="TemplateBuildException">The definition does not build, or a text cannot be written (TB9204).</exception>
    public static TemplateJsonDocument Export(ITemplateDefinition definition, TemplateBuildOptions options) =>
        Export(definition, options, new TemplateJsonExportOptions());

    /// <summary>
    /// Exports a definition; components registered in <paramref name="components"/> are written as references with
    /// their parameters, others as the blocks they produced.
    /// </summary>
    /// <param name="definition">The definition.</param>
    /// <param name="options">The options to compose with.</param>
    /// <param name="components">The registered components, or null.</param>
    /// <returns>The JSON and its assets.</returns>
    /// <exception cref="TemplateBuildException">The definition does not build, or a text cannot be written (TB9204).</exception>
    public static TemplateJsonDocument Export(ITemplateDefinition definition, TemplateBuildOptions options, ComponentCatalog? components) =>
        Export(definition, options, new TemplateJsonExportOptions { Components = components });

    /// <summary>
    /// Exports a definition with components and, for <see cref="TemplateJsonExportOptions.TextLanguages"/>, the
    /// translations in a <c>texts</c> section (from the definition's own texts if it was imported, then from
    /// <see cref="TemplateBuildOptions.Texts"/>).
    /// </summary>
    /// <param name="definition">The definition.</param>
    /// <param name="options">The options to compose with; their catalog supplies the translations.</param>
    /// <param name="export">What to write besides the definition.</param>
    /// <returns>The JSON and its assets.</returns>
    /// <exception cref="TemplateBuildException">The definition does not build, or a text cannot be written (TB9204).</exception>
    public static TemplateJsonDocument Export(ITemplateDefinition definition, TemplateBuildOptions options, TemplateJsonExportOptions export)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(export);
        ComposedTemplate composed = TemplateBuilder.Compose(definition, options, keyMarkers: true);
        EmbeddedTexts own = (definition as JsonDefinition)?.Texts ?? EmbeddedTexts.None;
        ITextCatalog catalog = options.Texts ?? TextCatalog.Empty;
        IReadOnlyList<CultureInfo> languages = export.TextLanguages ?? [];
        List<BuildDiagnostic> untranslated = new List<BuildDiagnostic>();
        Func<IReadOnlyList<string>, IReadOnlyList<TextSection>> texts = keys => languages.Count == 0
            ? own.Sections
            : keys.Select(key => new TextSection(key, Translations(key)))
                .Where(section => section.Translations.Count > 0)
                .ToList();
        (string json, IReadOnlyDictionary<string, byte[]> assets) = ModelJsonWriter.Write(composed, definition.Identity!, export.Components, texts, export.Indented);
        if (untranslated.Count > 0)
        {
            // Every text in the file has every language (the import's rule), so a missing one is named here.
            throw new TemplateBuildException(untranslated);
        }

        List<KeyValuePair<string, string>> Translations(string key)
        {
            List<KeyValuePair<string, string>> found = new List<KeyValuePair<string, string>>();
            foreach (CultureInfo language in languages)
            {
                if (own.Catalog.TryGet(key, language, out string text) || catalog.TryGet(key, language, out text))
                {
                    found.Add(new KeyValuePair<string, string>(language.Name, text));
                }
                else
                {
                    untranslated.Add(new BuildDiagnostic(
                        DiagnosticCodes.TextNotExportable,
                        $"The text '{key}' has no translation for '{language.Name}', which TemplateJsonExportOptions.TextLanguages asks for; add it to the catalog or leave the language out.")
                    { Location = "/texts/" + JsonComposition.Escape(key) });
                }
            }

            return found;
        }

        // The host shares the same objects with an import (TemplateJsonImportOptions.Shared); the check does it for it.
        CheckBuildsTheSame(definition, options, export, json, assets, composed.Context.Shared.Values.ToList());
        return new TemplateJsonDocument(json, assets);
    }

    /// <summary>
    /// The export checks itself: the JSON, imported and built, must give the bytes the definition gives, for the
    /// options' language and every language of the <c>texts</c> section the definition builds in. A text the code
    /// changed (<c>string.Format</c>, <c>ToUpper</c>) or one used where JSON cannot hold it would otherwise give a
    /// different template without a word: TB9204.
    /// </summary>
    private static void CheckBuildsTheSame(ITemplateDefinition definition, TemplateBuildOptions options, TemplateJsonExportOptions export, string json, IReadOnlyDictionary<string, byte[]> assets, IReadOnlyList<object> shared)
    {
        ITemplateDefinition imported;
        try
        {
            imported = Import(json, new TemplateJsonImportOptions { Assets = assets, Components = export.Components, Shared = shared, AllowRawXml = true, AcceptsAnyValueFormat = true, MaximumLength = int.MaxValue, MaximumValues = int.MaxValue });
        }
        catch (TemplateBuildException exception)
        {
            throw NotTheSame(options.Language, string.Join(" ", exception.Errors.Select(e => e.Code + ": " + e.Message)));
        }

        foreach (CultureInfo language in new[] { options.Language }.Concat(export.TextLanguages ?? []).DistinctBy(l => l.Name))
        {
            TemplateBuildOptions languageOptions = options with { Language = language };
            GeneratedTemplate expected = TemplateBuilder.Build(definition, languageOptions);

            string actual;
            try
            {
                actual = TemplateBuilder.Build(imported, languageOptions).ContentHash;
            }
            catch (TemplateBuildException exception)
            {
                throw NotTheSame(language, string.Join(" ", exception.Errors.Select(e => e.Code + ": " + e.Message)));
            }

            if (actual != expected.ContentHash)
            {
                throw NotTheSame(language, FirstDifference(expected, TemplateBuilder.Build(imported, languageOptions)));
            }
        }
    }

    /// <summary>Where the C# build and the JSON build part: the first paragraph whose text differs, or that the texts are equal.</summary>
    private static string FirstDifference(GeneratedTemplate csharp, GeneratedTemplate json)
    {
        List<string> expected = ParagraphTexts(csharp);
        List<string> actual = ParagraphTexts(json);
        for (int i = 0; i < Math.Max(expected.Count, actual.Count); i++)
        {
            string left = i < expected.Count ? expected[i] : "(none)";
            string right = i < actual.Count ? actual[i] : "(none)";
            if (left != right)
            {
                return $"paragraph {i + 1} reads \"{left}\" from C# but \"{right}\" from the JSON — a text changed by code (string.Format, ToUpper, concatenated into a quoted value) or used where the JSON cannot hold it.";
            }
        }

        return "the texts are the same, so something else differs — for example a column width or another value the definition computes per language, which the JSON holds only once.";
    }

    private static List<string> ParagraphTexts(GeneratedTemplate template) => ParagraphTexts(template.Content.ToArray(), template.Format);

    private static List<string> ParagraphTexts(byte[] package, TriasDev.Templify.Core.TemplateFormat format)
    {
        using System.IO.Compression.ZipArchive zip = new System.IO.Compression.ZipArchive(new MemoryStream(package));
        string part = format == TriasDev.Templify.Core.TemplateFormat.Docx ? "word/document.xml" : "content.xml";
        using Stream stream = zip.GetEntry(part)!.Open();
        System.Xml.Linq.XDocument document = System.Xml.Linq.XDocument.Load(stream);
        return document.Descendants()
            .Where(e => e.Name.LocalName is "p" or "h")
            .Select(p => string.Concat(p.DescendantNodes().OfType<System.Xml.Linq.XText>().Where(t => t.Parent!.Name.LocalName != "instrText").Select(t => t.Value)))
            .ToList();
    }

    private static TemplateBuildException NotTheSame(CultureInfo language, string reason) =>
        new TemplateBuildException([new BuildDiagnostic(DiagnosticCodes.TextNotExportable, $"The JSON would not build the same template for {language.Name}: {reason}")]);

    /// <summary>
    /// Describes the definition format for an agent: every construct with where it is written, its keys, what they take
    /// and an example; the value forms; with options, the host's components and the data paths. Deterministic JSON.
    /// </summary>
    /// <param name="options">The components and data to list; null for the format alone.</param>
    /// <returns>The description as indented JSON.</returns>
    public static string Describe(TemplateJsonDescribeOptions? options = null) => TemplateJsonDescribe.Write(options ?? new TemplateJsonDescribeOptions());

    /// <summary>
    /// The JSON Schema (draft 2020-12) of the definition format, for editors and agents that validate on their side.
    /// With components, a component reference must name a registered component and give its parameters. The import
    /// stays the authority: it also checks conditions, paths, styles and data.
    /// </summary>
    /// <param name="components">The host's registered components; null to accept any component name.</param>
    /// <returns>The schema as indented JSON.</returns>
    public static string Schema(ComponentCatalog? components = null) => JsonSchemaWriter.Write(components);

    /// <summary>
    /// The outline of a definition, for an agent to find its way without reading all of it: every block, row, cell with
    /// blocks of its own, list item, elseIf branch, in document order (page parts first, then the content), with its
    /// JSON pointer, its kind, a short label and its depth. It reads the JSON as it is; it does not check it.
    /// </summary>
    /// <param name="json">The definition.</param>
    /// <returns>The outline.</returns>
    /// <exception cref="ArgumentException">The text is not JSON.</exception>
    public static IReadOnlyList<TemplateJsonNode> Outline(string json) => JsonOutline.Build(json);

    /// <summary>One part of a definition by JSON pointer (RFC 6901), for example <c>/content/3/blocks/1</c>.</summary>
    /// <param name="json">The definition.</param>
    /// <param name="pointer">The pointer; empty for the whole definition.</param>
    /// <returns>The part as indented JSON.</returns>
    /// <exception cref="ArgumentException">The text is not JSON, or the pointer is malformed or names nothing.</exception>
    public static string Read(string json, string pointer)
    {
        JsonNode? node = JsonPointer.Resolve(JsonOutline.Parse(json), pointer);
        return node is null ? "null" : node.ToJsonString(new System.Text.Json.JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
    }

    /// <summary>
    /// Applies a JSON Patch (RFC 6902: add, remove, replace, move, copy, test) to a definition, all operations or none,
    /// and checks the result like <see cref="TemplateInspector.CheckDefinition"/>: the import with the data catalogue
    /// and, with <paramref name="build"/>, the build. The host saves <see cref="TemplatePatchResult.Json"/> when the check
    /// is Ok; an agent reads the problems, located by JSON pointer, and sends the next patch.
    /// </summary>
    /// <param name="json">The definition.</param>
    /// <param name="patch">The patch: a JSON array of operations.</param>
    /// <param name="import">The import options; <see cref="TemplateJsonImportOptions.Data"/> is required.</param>
    /// <param name="build">The options to build with; null to check the import only.</param>
    /// <returns>Whether it applied, the new definition and its check.</returns>
    /// <exception cref="ArgumentException">The definition is not JSON, or the import options have no data catalogue.</exception>
    public static TemplatePatchResult Patch(string json, string patch, TemplateJsonImportOptions import, TemplateBuildOptions? build = null)
    {
        ArgumentNullException.ThrowIfNull(patch);
        ArgumentNullException.ThrowIfNull(import);
        if (import.Data is null)
        {
            throw new ArgumentException("Checking a patched definition needs the current data catalogue (TemplateJsonImportOptions.Data).", nameof(import));
        }

        JsonNode document = JsonOutline.Parse(json);
        string text;
        try
        {
            JsonNode? patched = JsonPatch.Apply(document, patch, document.ToJsonString(JsonPatch.Compact).Length, import.MaximumLength);

            // Compact, as the patch's length was counted: indenting a deeply nested value can multiply its length.
            text = patched is null ? "null" : patched.ToJsonString(JsonPatch.Compact);
        }
        catch (Exception exception) when (exception is JsonPatchException or InvalidOperationException)
        {
            int index = exception is JsonPatchException failed ? failed.Index : -1;
            TemplateCheckProblem problem = new TemplateCheckProblem(CheckCodes.PatchFailed, TemplateCheckSeverity.Error, exception.Message)
            {
                Location = index < 0 ? string.Empty : "/" + index.ToString(System.Globalization.CultureInfo.InvariantCulture),
            };
            return new TemplatePatchResult(false, json, new TemplateCheckResult(TriasDev.Templify.Core.TemplateFormat.Unknown, null, [problem]));
        }

        return new TemplatePatchResult(true, text, TemplateInspector.CheckDefinition(text, import, build));
    }

    /// <summary>
    /// Builds a definition and fills it, so an agent (or the person it works for) sees the result: the filled
    /// document and its text. Problems never throw: an import or build error, a fill failure or bad data JSON gives no
    /// document and a Broken check; values the data lacks are warnings.
    /// </summary>
    /// <param name="json">The definition.</param>
    /// <param name="import">The import options (assets, components, …); a data catalogue is not needed.</param>
    /// <param name="build">The format, language and texts to build with.</param>
    /// <param name="data">The data as JSON; null to fill with the contract's witness (every value present).</param>
    /// <returns>The preview.</returns>
    public static TemplatePreview Preview(string json, TemplateJsonImportOptions import, TemplateBuildOptions build, string? data = null)
    {
        ArgumentNullException.ThrowIfNull(json);
        ArgumentNullException.ThrowIfNull(import);
        ArgumentNullException.ThrowIfNull(build);
        static TemplatePreview Failed(IEnumerable<TemplateCheckProblem> problems) =>
            new TemplatePreview(new TemplateCheckResult(TriasDev.Templify.Core.TemplateFormat.Unknown, null, problems.ToList()), null, null);

        GeneratedTemplate template;
        try
        {
            template = TemplateBuilder.Build(Import(json, import), build);
        }
        catch (TemplateBuildException exception)
        {
            return Failed(exception.Errors.Select(TemplateInspector.AsProblem));
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException)
        {
            return Failed([TemplateInspector.AsProblem(exception)]);
        }

        TriasDev.Templify.Core.TemplateProcessor processor = new TriasDev.Templify.Core.TemplateProcessor(
            new TriasDev.Templify.Core.PlaceholderReplacementOptions { Culture = build.Language });
        using Stream input = template.OpenRead();
        using MemoryStream output = new MemoryStream();
        TriasDev.Templify.Core.ProcessingResult result;
        try
        {
            result = data is null
                ? processor.ProcessTemplate(input, output, template.Contract.CreateWitness())
                : processor.ProcessTemplate(input, output, data);
        }
        catch (Exception exception) when (exception is System.Text.Json.JsonException or ArgumentException)
        {
            return Failed([new TemplateCheckProblem(CheckCodes.WrongKind, TemplateCheckSeverity.Error, "The data is not JSON: " + exception.Message)]);
        }

        if (!result.IsSuccess)
        {
            return Failed([new TemplateCheckProblem(CheckCodes.WrongKind, TemplateCheckSeverity.Error, result.ErrorMessage ?? "Filling failed.")]);
        }

        // The fill's warnings (a loop over missing data, a failed expression) and every value the data lacks.
        List<TemplateCheckProblem> warnings = result.Warnings
            .Select(w => new TemplateCheckProblem(w.VariableName is null ? CheckCodes.WrongKind : CheckCodes.UnknownPath, TemplateCheckSeverity.Warning, w.Message) { DataPath = w.VariableName })
            .ToList();
        warnings.AddRange(result.MissingVariables
            .Distinct(StringComparer.Ordinal)
            .Where(path => !warnings.Any(w => w.DataPath == path))
            .Select(path => new TemplateCheckProblem(CheckCodes.UnknownPath, TemplateCheckSeverity.Warning, $"The data has no value for '{path}'; the placeholder stays.") { DataPath = path }));
        byte[] filled = output.ToArray();
        return new TemplatePreview(new TemplateCheckResult(template.Format, null, warnings), filled, PreviewText.Of(filled, template.Format));
    }

    /// <summary>
    /// Imports a JSON definition. The result builds with <see cref="TemplateBuilder.Build"/> like a C# definition;
    /// problems are reported as build errors with the JSON pointer in <see cref="BuildDiagnostic.Location"/>.
    /// </summary>
    /// <param name="json">The JSON text.</param>
    /// <param name="options">The assets and what the import allows; null for none.</param>
    /// <returns>The definition.</returns>
    /// <exception cref="TemplateBuildException">The text is not a JSON definition (TB9200).</exception>
    public static ITemplateDefinition Import(string json, TemplateJsonImportOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(json);
        options ??= new TemplateJsonImportOptions();
        if (json.Length > options.MaximumLength)
        {
            throw TooLarge($"The definition has {json.Length} characters; at most {options.MaximumLength} are accepted (TemplateJsonImportOptions.MaximumLength).");
        }

        System.Text.Json.JsonElement root;
        try
        {
            using System.Text.Json.JsonDocument document = System.Text.Json.JsonDocument.Parse(json);
            root = document.RootElement.Clone();
        }
        catch (System.Text.Json.JsonException exception)
        {
            throw Invalid(string.Empty, "The text is not JSON: " + exception.Message);
        }

        if (!WithinValues(root, options.MaximumValues))
        {
            throw TooLarge($"The definition has more than {options.MaximumValues} JSON values (TemplateJsonImportOptions.MaximumValues).");
        }

        if (root.ValueKind != System.Text.Json.JsonValueKind.Object
            || !root.TryGetProperty("templifyDefinition", out System.Text.Json.JsonElement version)
            || version.ValueKind != System.Text.Json.JsonValueKind.Number
            || !version.TryGetInt32(out int formatVersion)
            || formatVersion != ModelJsonWriter.FormatVersion)
        {
            throw Invalid("/templifyDefinition", $"A JSON definition starts with \"templifyDefinition\": {ModelJsonWriter.FormatVersion}.");
        }

        if (!root.TryGetProperty("identity", out System.Text.Json.JsonElement identity)
            || identity.ValueKind != System.Text.Json.JsonValueKind.Object
            || !identity.TryGetProperty("id", out System.Text.Json.JsonElement id) || id.ValueKind != System.Text.Json.JsonValueKind.String
            || !identity.TryGetProperty("version", out System.Text.Json.JsonElement number))
        {
            throw Invalid("/identity", "The identity { \"id\": …, \"version\": … } is missing or incomplete.");
        }

        if (number.ValueKind != System.Text.Json.JsonValueKind.Number || !number.TryGetInt32(out int identityVersion))
        {
            throw Invalid("/identity/version", "The identity's version is a whole number, for example 1.");
        }

        JsonDefinition definition = new JsonDefinition(root, new TemplateIdentity(id.GetString()!, identityVersion), options);
        CheckStructure(definition);
        return definition;
    }

    /// <summary>
    /// Composes the definition once without a language, keeping only the problems of the JSON itself (structure,
    /// assets, raw XML, data paths): those are thrown now, together. The composers' rules are checked at build time.
    /// </summary>
    private static void CheckStructure(JsonDefinition definition)
    {
        BuildContext context = new BuildContext();
        TemplateComposer composer = new TemplateComposer(context, new TemplateTexts(context, TextCatalog.Empty, System.Globalization.CultureInfo.InvariantCulture));
        definition.Compose(composer);
        List<BuildDiagnostic> problems = context.Errors
            .Where(e => e.Code is DiagnosticCodes.InvalidJson or DiagnosticCodes.RawXmlNotAllowed or DiagnosticCodes.UnknownDataPath)
            .ToList();
        if (problems.Count > 0)
        {
            throw new TemplateBuildException(problems);
        }
    }

    private static TemplateBuildException TooLarge(string message) =>
        new TemplateBuildException([new BuildDiagnostic(DiagnosticCodes.DefinitionTooLarge, message) { Location = string.Empty }]);

    /// <summary>Whether a JSON value holds at most <paramref name="maximum"/> values, itself included (iterative: no deep recursion).</summary>
    private static bool WithinValues(System.Text.Json.JsonElement root, int maximum)
    {
        Stack<System.Text.Json.JsonElement> pending = new Stack<System.Text.Json.JsonElement>();
        pending.Push(root);
        long count = 0;
        while (pending.Count > 0)
        {
            if (++count > maximum)
            {
                return false;
            }

            System.Text.Json.JsonElement element = pending.Pop();
            if (element.ValueKind == System.Text.Json.JsonValueKind.Object)
            {
                foreach (System.Text.Json.JsonProperty property in element.EnumerateObject())
                {
                    pending.Push(property.Value);
                }
            }
            else if (element.ValueKind == System.Text.Json.JsonValueKind.Array)
            {
                foreach (System.Text.Json.JsonElement item in element.EnumerateArray())
                {
                    pending.Push(item);
                }
            }
        }

        return true;
    }

    private static TemplateBuildException Invalid(string location, string message) =>
        new TemplateBuildException([new BuildDiagnostic(DiagnosticCodes.InvalidJson, message) { Location = location }]);
}
