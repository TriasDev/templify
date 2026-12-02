# Builder input limits Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Check, Preview and Patch stay fast and small on hostile input (#302).

**Architecture:** a shared-item witness list for both witnesses; limit options on check and import options; size,
depth and count guards in the patch applier.

**Tech Stack:** .NET 11/10, xUnit v3, System.Text.Json, System.IO.Compression, XmlReader.

**Spec:** `docs/superpowers/specs/2026-12-02-builder-input-limits-design.md`

## Global Constraints

- Builder API is experimental (`[TPLB001]` lines in `PublicAPI.Unshipped.txt`); core untouched.
- Limits give problems (TB9300 / TB9206 / TB9207), never exceptions.
- Defaults: entries 1,000; unpacked 64 MiB; markup 8 MiB; paragraph 20,000 chars; definition 1,000,000 chars and
  100,000 values; patch 1,000 operations, depth 64.

## Review Focus

- A real template (sample, 100+ paragraphs, images) passes Check and Preview unchanged.
- Indexed paths still resolve in fills (`IndexedPathTests` stay green).
- Patch: legitimate `copy`/`move` of a section still works.
- ODT uploads hit the same limits (content.xml / styles.xml, `text:p`/`text:h`).
- A damaged ZIP is not reported as a limit (the engine's syntax error stays).

---

### Task 1: Shared-item witness

**Files:** Create `src/TriasDev.Templify.Builder/Typed/WitnessList.cs`; modify `DataContract.cs` (WitnessNode.ToData),
`Typed/DataCatalog.cs` (CreateWitness); test `tests/TriasDev.Templify.Builder.Tests/InputLimitTests.cs`.

- [ ] Tests: `Preview_DeepIndexedPath_IsFastAndSmall` (definition with `{{c0[999].c1[999].c2[999].leaf}}`, Preview
  without data completes < 1 s, allocations < 100 MB, a document comes back);
  `Check_IndexedPlaceholderAndNestedLoops_IsFastAndSmall` (DOCX with `{{order.lines[999].description}}` and three
  nested loops over catalogue collections; Check < 1 s, < 100 MB); `Witness_IndexedItem_Resolves`.
- [ ] Run, watch the first two fail (timeout/OOM guard via allocation assertion).
- [ ] `WitnessList(object? item, int count)`: `IList`, read-only, enumerates `[item]`.
- [ ] Green, plus `IndexedPathTests`, `DataContractTests`, `TemplateCheckTests`.

### Task 2: Definition limits (TB9206)

**Files:** `Json/TemplateJsonImportOptions.cs`, `Json/TemplateJson.cs` (Import), `BuildContext.cs` (code), PublicAPI.

- [ ] Tests: just below / just above for `MaximumLength` and `MaximumValues` (Import throws TemplateBuildException with
  TB9206 at `""`; CheckDefinition returns it as a problem).
- [ ] Implement; count values iteratively over the parsed `JsonElement`.

### Task 3: Patch limits (TB9207)

**Files:** `Json/JsonPatch.cs`, `Json/TemplateJson.cs` (Patch passes limits).

- [ ] Tests: `Patch_SelfCopies_AreRefused` (23 × copy `/content` → `/content/-`: not applied, TB9207, < 1 s);
  `Patch_CopyIntoItsOwnSource_IsRefused`; `Patch_TooManyOperations` (1,000 ok-shaped `test` ops pass, 1,001 → TB9207
  at `/1000`); `Patch_TooDeep` (TB9207, no exception); size just below/above with a small `MaximumLength`.
- [ ] Implement `JsonPatch.Apply(document, patch, maximumLength)`.

### Task 4: Check limits (TB9300)

**Files:** `TemplateCheck.cs` (options), `TemplateInspector.cs` (pre-scan), new `PackageLimits.cs`.

- [ ] Tests per limit, DOCX and ODT where it matters: entries, unpacked (zip with a large stored media entry), markup,
  paragraph length (just below Ok, just above TB9300 with Location naming the entry); a damaged ZIP keeps its old
  result.
- [ ] Implement a pre-scan reading every entry through a counting stream; XmlReader (DTD prohibited) for paragraph
  text in `.xml` entries.

### Task 5: Property test, docs, core issue

- [ ] `Limits_RandomNestingAndIndexes_StayBounded`: seeded random definitions (loop depth 1–6, indexes 0–999) through
  Preview and CheckDefinition + built upload through Check; each < 2 s and < 100 MB.
- [ ] Docs: limits table and the agent-input sentence in `docs/for-developers/template-builder.md`.
- [ ] File the core issue for the quadratic unterminated-tag scan; link it in #302.
