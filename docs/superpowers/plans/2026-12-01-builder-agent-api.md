# Builder agent API (#274) Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Describe, Schema, Outline, Read, Patch and Preview for JSON definitions, as library functions a host's agent tools call.

**Architecture:** An internal vocabulary table (`Json/JsonVocabulary.cs`) describes every JSON construct; Describe and Schema render it, and a test cross-checks it against the reader's "allowed here" lists. Outline/Read/Patch work on `System.Text.Json.Nodes`; Patch and Preview reuse `TemplateJson.Import`, `TemplateInspector.CheckDefinition` and `TemplateProcessor`.

**Tech Stack:** .NET 11, System.Text.Json(.Nodes), xUnit v3; test-only JsonSchema.Net to validate the schema.

**Spec:** `docs/superpowers/specs/2026-12-01-builder-agent-api-design.md`

## Global Constraints

- Builder only; no new package dependency of the library. A test-only package goes in through a separate `build(deps)` commit (Directory.Packages.props + lock files).
- New public API recorded in `src/TriasDev.Templify.Builder/PublicAPI.Unshipped.txt` (`$S/apisync.py`).
- Deterministic output: Describe and Schema are byte-identical for the same input (ordinal ordering).
- Diagnostics keep JSON-pointer locations; new code TB9207 (patch failed) only.
- Format with `dotnet format --include` the builder dirs; full check `$S/check.sh`.

## Review Focus

1. A construct or key the reader accepts but the vocabulary misses (or the reverse) — the cross-check test must cover every construct, including inlines, rows, cells, list items, styles, page, theme.
2. JSON pointer escaping (`~0`, `~1`) and array index `-` in Patch/Read; a pointer into a string-form paragraph.
3. Patch atomicity: a failing op in the middle leaves the input unchanged; `move` into its own child is an error.
4. Preview with a definition that imports but does not build, and with data that fails the fill — no exception escapes.
5. Schema accepts every exported definition of the sample and the test suite's JSON fixtures, and rejects an unknown key.

---

### Task 1: Vocabulary and Describe

**Files:** Create `Json/JsonVocabulary.cs` (internal), `Json/TemplateJsonDescribeOptions.cs`; modify `Json/TemplateJson.cs`. Test: `JsonVocabularyTests.cs`.

**Interfaces:**
- Produces: `internal sealed record VocabularyKey(string Name, ValueKind Kind, bool Required, string Description)`; `internal sealed record Construct(string Name, string Group, string? Discriminator, IReadOnlyList<VocabularyKey> Keys, string Description, string Example)`; `internal enum ValueKind { Text, Template, Number, Integer, Boolean, Length, Color, Line, Lines, Padding, Condition, Path, Format, StyleId, Blocks, Inlines, Rows, Cells, Items, Object, Array, Any }`; `internal static class JsonVocabulary { IReadOnlyList<Construct> All; }`. Groups: `root`, `style`, `page`, `block`, `row`, `cell`, `item`, `inline`, `value`.
- Produces: `public static string TemplateJson.Describe(TemplateJsonDescribeOptions? options = null)` — JSON `{ "formatVersion": 1, "constructs": [...], "values": {...}, "components": [...], "data": {...}? }`; components list name and parameters (`name`, `type`: path/text/number/boolean/enum(values)/style/length/color/list of …).

- [ ] Step 1: failing tests — `EveryConstruct_ExampleImports` (each example wrapped in a minimal definition at the right place imports and builds DOCX); `EveryConstruct_KeysMatchTheReader` (example + `"zzzUnknown": 1` → TB9200 whose message's "allowed here:" list equals the construct's keys, as sets); `Describe_ListsRegisteredComponents` (sample `SampleRunner.Components` → `terms`, `address` with their parameters and types); `Describe_IncludesDataWhenGiven`; `Describe_IsDeterministic`.
- [ ] Step 2: run, FAIL. `dotnet test tests/TriasDev.Templify.Builder.Tests --filter FullyQualifiedName~JsonVocabularyTests`
- [ ] Step 3: implement; component parameter types from `ComponentCatalog.Registration` (add an internal `Parameters` accessor).
- [ ] Step 4: PASS; whole builder suite green.
- [ ] Step 5: apisync, format, commit `feat(builder): describe the JSON vocabulary for agents (#274)`.

### Task 2: JSON Schema

**Files:** Create `Json/JsonSchemaWriter.cs`; modify `TemplateJson.cs`. Test: `JsonSchemaTests.cs`. Build commit: test package `JsonSchema.Net` in `Directory.Packages.props`, test csproj, lock files.

**Interfaces:** `public static string TemplateJson.Schema(ComponentCatalog? components = null)` — draft 2020-12, `$defs` per construct, `additionalProperties: false`, required keys; a block is a string or one of the block constructs (each requiring its discriminator); value kinds map to patterns (Length `^-?[0-9]+(\.[0-9]+)?(pt|mm|cm|in)$`, Color `^(#[0-9A-Fa-f]{6}|\$[A-Za-z][A-Za-z0-9]*)$`); components: `component` enum of registered names when given.

- [ ] Step 1: failing tests — `Schema_AcceptsTheSampleExport` (OrderConfirmation exported with components, both languages' texts); `Schema_AcceptsEveryVocabularyExample`; `Schema_RejectsAnUnknownKey`; `Schema_RejectsAnUnknownComponent_WhenComponentsGiven`; `Schema_IsDeterministic`.
- [ ] Step 2–4: FAIL → implement → PASS.
- [ ] Step 5: commits `build(deps): JsonSchema.Net for builder tests` then `feat(builder): JSON Schema of the definition format (#274)`.

### Task 3: Outline and Read

**Files:** Create `Json/JsonPointer.cs` (internal: parse/escape, resolve on `JsonNode`), `Json/TemplateJsonNode.cs`; modify `TemplateJson.cs`. Test: `JsonOutlineTests.cs`.

**Interfaces:** `public sealed record TemplateJsonNode(string Pointer, string Kind, string Label, int Depth)`; `TemplateJson.Outline(string json)`; `TemplateJson.Read(string json, string pointer)`; internal `JsonPointer.Parse(string) : IReadOnlyList<string>`, `JsonPointer.Escape(string)`.

- [ ] Step 1: failing tests — `Outline_ListsBlocksWithPointersAndLabels` (sample export: sections, headings' text, tables, conditions, loops, components, nested depth); `Read_ReturnsTheSubtree`; `Read_EscapedPointer` (`~1`, `~0` in a style name); `Read_MissingOrMalformed_Throws`; `Outline_StringParagraph_IsParagraph`.
- [ ] Step 2–4: FAIL → implement → PASS. Step 5: commit `feat(builder): outline and read a JSON definition by pointer (#274)`.

### Task 4: Patch

**Files:** Create `Json/JsonPatch.cs` (internal RFC 6902 on `JsonNode`), `Json/TemplatePatchResult.cs`; modify `TemplateJson.cs`, `TemplateCheck.cs` (TB9207 in `CheckCodes`). Test: `JsonPatchTests.cs`.

**Interfaces:** `public sealed class TemplatePatchResult { bool Applied; string Json; TemplateCheckResult Check; }`; `TemplateJson.Patch(string json, string patch, TemplateJsonImportOptions import, TemplateBuildOptions? build = null)` (throws `ArgumentException` without `import.Data`, like CheckDefinition).

- [ ] Step 1: failing tests — each op on a definition (`add` with `-`, `remove` a section, `replace` a paragraph text, `move` a block, `copy`, `test` pass/fail); `FailingOp_LeavesTheInputUnchanged` (op 2 of 3 fails → Applied false, Json == input, problem TB9207 at `/1`); `MoveIntoOwnChild_Fails`; `PatchedButBroken_ReportsTheProblemAtItsPointer` (unknown data path → Applied true, Status Broken, TB9203 location); `NotJson_Fails`.
- [ ] Step 2–4: FAIL → implement → PASS. Step 5: commit `feat(builder): apply a JSON Patch to a definition and check it (#274)`.

### Task 5: Preview

**Files:** Create `Json/TemplatePreview.cs`; modify `TemplateJson.cs`. Test: `JsonPreviewTests.cs`.

**Interfaces:** `public sealed class TemplatePreview { TemplateCheckResult Check; byte[]? Document; string? Text; }`; `TemplateJson.Preview(string json, TemplateJsonImportOptions import, TemplateBuildOptions build, string? data = null)`.

- [ ] Step 1: failing tests — `Preview_FillsWithData` (both formats, text contains filled values); `Preview_WithoutData_UsesTheWitness`; `Preview_BrokenDefinition_ReturnsProblems_NoDocument`; `Preview_FillFailure_IsAProblem` (loop over a value); `Preview_BadDataJson_IsAProblem`.
- [ ] Step 2–4: FAIL → implement → PASS. Step 5: commit `feat(builder): preview a JSON definition (#274)`.

### Task 6: Docs and agent trial

**Files:** `docs/for-developers/template-builder.md` (section "Agent API": the six functions, a host tool mapping table, TB9207), builder README if it lists the API.

- [ ] Step 1: docs; full `$S/check.sh` → ALL CHECKS PASSED; commit `docs(builder): agent API (#274)`.
- [ ] Step 2: trial — a Haiku subagent gets the sample definition and only these functions (via a tiny test-project harness or a scratch console that exposes them as commands) and 6–8 tasks; record results privately in `.superpowers/reviews/2026-12-01-agent-api/`; fix what the trial shows is unclear (descriptions, messages), each with a test.
