# Builder: limits for Check, Preview and Patch on untrusted input (#302)

**Status:** approved without a design checkpoint (the maintainer accepts the reviewer's proposal, issue #302).

## Intent

`TemplateInspector.Check`, `TemplateJson.Preview` and `TemplateJson.Patch` are called by an agent host with input it
does not control. A few hundred bytes must not exhaust memory or keep a core busy for minutes. Every limit gives a
result with a problem, never an exception.

## Goals

- The three inputs from the issue (indexed placeholder + 3 nested loops in an upload; `c0[999].c1[999].c2[999]` in a
  definition; 23 self-copies in a patch) return within 1 s and well under 100 MB.
- Limits on uploads (Check), definitions (Import and everything built on it) and patches, with documented defaults.

Non-goals: limits on the host's own data in `Preview(…, data)` (the host owns it); the core's quadratic scan of
unterminated tags (a separate core issue; the paragraph limit below bounds it for Check).

## Design

1. **Witness: one shared item per collection.** A collection in witness data is a `WitnessList`: a read-only `IList`
   whose `Count` is what the highest index needs (`[999]` → 1000), whose indexer returns the one shared item, and which
   *enumerates one item*. The core indexes through `IList` and loops through `IEnumerable`, so indexed paths resolve
   and every loop runs once. Witness data is linear in the contract, and a trial fill or a preview without data is
   linear in the template. Used by `DataContract.CreateWitness` (Preview, test kit) and `DataCatalog.CreateWitness`
   (Check). Ruling: with one enumerated item there is no product of loop sizes left, so no separate fill budget.
2. **Check limits** in `TemplateCheckOptions`, counted while reading the package (declared sizes can lie):
   `MaximumEntries` (1,000), `MaximumUnpackedSize` (64 MiB, all entries), `MaximumMarkupSize` (8 MiB, `.xml`/`.rels`
   entries: what the engine parses), `MaximumParagraphLength` (20,000 characters of text in one paragraph). Exceeding
   one is TB9300 at the entry (`word/document.xml`), the paragraph limit also names the paragraph number. The check
   stops there (no validation, no fill).
3. **Definition limits** in `TemplateJsonImportOptions`: `MaximumLength` (1,000,000 characters) and `MaximumValues`
   (100,000 JSON values: objects, arrays, strings, numbers, …). Exceeding one is the new code TB9206 at `""`. All JSON
   functions that import (Import, CheckDefinition, Patch's check, Preview) inherit them.
4. **Patch limits**: at most 1,000 operations; the patched document's size, estimated per operation (stored length,
   plus the value's length for add/replace and the copied node's serialised length for copy/move), stays within the
   import's `MaximumLength`; its depth stays within 64 (the target pointer's tokens plus the value's depth); `copy`
   into its own source is refused like `move`. Each is TB9207 at the operation (`/n`).
5. **Docs**: the developer docs list the limits and defaults, and tell hosts to cap agent input.
