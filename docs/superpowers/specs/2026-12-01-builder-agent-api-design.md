# Builder: agent API for JSON definitions (#274) — design

Issue #274 (epic #261). Phase 3 delivered the JSON definition format (import, export, components, JSON-pointer
diagnostics, `DataCatalog.ToJson`, `TemplateInspector.CheckDefinition`). What an agent still lacks is a way to learn the
vocabulary, find its way around a definition without reading all of it, change it in small validated steps, and see the
result. The maintainer agreed (2026-12-01): **library only**. The host keeps storage, auth, chat, the MCP server and PDF
conversion; Templify provides the functions the host's tools call.

## Goals

1. **Describe** — what an agent must know before editing: every JSON construct with its keys, what each key takes and
   one example; the value forms (lengths, colours, lines, padding, conditions, formats); the host's registered
   components with their parameters; optionally the data paths (`DataCatalog`).
2. **Schema** — a JSON Schema (draft 2020-12) of the format, generated from the same description, for editors and
   agents that validate on their side.
3. **Outline and Read** — an outline of a definition (pointer, kind, short label per block, nested), and one subtree by
   JSON pointer.
4. **Patch** — apply a JSON Patch (RFC 6902: add, remove, replace, move, copy, test) atomically, then check the result
   exactly like `CheckDefinition`; return the new JSON and the problems.
5. **Preview** — build and fill with given data (or the contract's witness), return the filled document and its text.

## Non-goals

MCP server, chat, storage, PDF, YAML, schema migrations (the format is version 1; migrations come with version 2).

## Approaches

1. **Hand-written vocabulary as data, cross-checked against the reader — chosen.** One internal table describes each
   construct (name, discriminating key, keys with a value kind, required flag, description, example). Describe and
   Schema render it. A test proves it matches the reader: for every construct it imports the example (it must be
   valid) and the example plus an unknown key, and compares the reader's "allowed here: …" list with the described
   keys. Drift fails the build.
2. Derive the vocabulary by refactoring the reader around a shared key table — rejected: touches ~45 call sites of a
   working reader for the same guarantee the cross-check gives.
3. Reflection over the C# composers — rejected: the JSON keys are not the C# names and the reader adds forms (strings
   as paragraphs, shorthands) that the composers do not show.

## Design

Public API in `TriasDev.Templify.Builder.Json` (all additive):

```csharp
string TemplateJson.Describe(TemplateJsonDescribeOptions? options = null);   // JSON text for an agent
string TemplateJson.Schema(ComponentCatalog? components = null);              // JSON Schema text
IReadOnlyList<TemplateJsonNode> TemplateJson.Outline(string json);            // flat, in document order, with depth
string TemplateJson.Read(string json, string pointer);                        // the subtree, indented
TemplatePatchResult TemplateJson.Patch(string json, string patch, TemplateJsonImportOptions import, TemplateBuildOptions? build = null);
TemplatePreview TemplateJson.Preview(string json, TemplateJsonImportOptions import, TemplateBuildOptions build, string? data = null);
```

- `TemplateJsonDescribeOptions { ComponentCatalog? Components; DataCatalog? Data }`.
- `TemplateJsonNode(string Pointer, string Kind, string Label, int Depth)`: kind is the construct name (`paragraph`,
  `table`, `section`, `if`, `forEach`, `component`, …); label is a short human summary (the section name, the first
  40 characters of a paragraph's text, a condition, a loop's collection, a component's name).
- `Read` throws `ArgumentException` for a malformed pointer or a missing target.
- `TemplatePatchResult { bool Applied; string Json; TemplateCheckResult Check }`: `Applied` is false when the patch
  itself fails (bad JSON, unknown op, missing path, failed `test`): then `Json` is the input unchanged and `Check` has
  one problem with a new code TB9207 at the failing operation (`/3` of the patch). Otherwise `Json` is the patched text
  (indented) and `Check` is `CheckDefinition(patched, import, build)`; the host saves only when the status is Ok (or
  accepts warnings).
- `TemplatePreview { TemplateCheckResult Check; byte[]? Document; string? Text }`: when the definition does not
  import or build, `Document`/`Text` are null and `Check` says why. `data` is JSON; null means the contract's witness.
  Filling uses Templify's `TemplateProcessor`; fill errors become a problem (TB9302 as in `Check`). `Text` is the
  filled document's paragraphs, one per line.
- Data catalogue: Patch requires `import.Data` (as `CheckDefinition`); Preview does not.

## Constraints

- Builder project only; no new package dependencies (JSON Patch and pointers implemented on `System.Text.Json.Nodes`).
- `PublicAPI.Unshipped.txt` updated; the describe output and schema are deterministic (stable order).
- A trial with a small model (Haiku) through these functions only, on 6–8 realistic edit tasks, before closing; its
  report stays private (`.superpowers/reviews/`, gitignored).

## Left to the builder

Exact wording of descriptions, the label rules, the schema's treatment of open-ended values (conditions and formats
are strings with a description, not grammars), code TB9207's message.
