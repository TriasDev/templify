# Builder formatting gaps (#296) Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Paragraph layout options, spacer, short rule, paragraph-style bottom border, per-side padding and borders,
table indent and space before, and no stacked spacer paragraphs — in C#, model, DOCX, ODT and JSON.

**Architecture:** Each construct goes through the same path: public composer method → internal model field →
`DocxWriter` / `OdtWriter` → `JsonDefinition` (import) and `ModelJsonWriter` (export). `BuilderHarness.AssertInvariants`
checks package validity and the byte-identical JSON round trip for every test definition that uses it.

**Tech Stack:** .NET 11 / C#, DocumentFormat.OpenXml, System.Xml.Linq, xUnit v3, LibreOffice (`soffice`) for round trips.

**Spec:** `docs/superpowers/specs/2026-12-01-builder-formatting-gaps-design.md`

## Global Constraints

- Builder only (`src/TriasDev.Templify.Builder`, `tests/TriasDev.Templify.Builder.Tests`); the core library is untouched.
- Every new public symbol goes into `src/TriasDev.Templify.Builder/PublicAPI.Unshipped.txt` (sync with `$S/apisync.py <worktree>`).
- Byte-identical round trip C# → JSON → import → build stays; definitions without the new options build byte-identically to before (F13 aside).
- Every new construct: both formats, JSON import + export, a LibreOffice round-trip test (`[Trait("Category", "LibreOffice")]`), 0 skipped locally.
- Format with `dotnet format --include <builder dirs>` only; full check `$S/check.sh <worktree>`.
- Commits on `feat/fmt-296`, merged into `feature/builder` afterwards; no PR. Public repo: no customer names in text.

## Review Focus

1. A paragraph with options that also gets its style by inheritance (table cell, row style, default style) keeps the options — `StyleInheritance` rebuilds the record with `with`. Test in Task 1.
2. ODT paragraph with a right tab **and** options gets one automatic style with both (no lost tab stop). Test in Task 1.
3. Cell padding wider than its column: build error, not a negative content frame. Test in Task 4.
4. A header cell with its own bottom border and a table-style header rule: the cell's own line wins on DOCX and ODT. Test in Task 5.
5. A cell whose whole content is a conditional without else still ends with a paragraph after filling with the condition false (F13 must not drop that spacer). Test in Task 7.

---

### Task 1: Paragraph options

**Files:**
- Create: `src/TriasDev.Templify.Builder/ParagraphOptions.cs`
- Modify: `Model/DocumentModel.cs` (ParagraphBlock), `BlockComposer.cs`, `Writers/DocxWriter.cs` (`WriteParagraph`), `Writers/OdtWriter.cs` (`WriteParagraph`, `RightTabStyle`), `Json/JsonDefinition.cs` (`Block`/`Paragraph`), `Json/ModelJsonWriter.cs`
- Test: `tests/TriasDev.Templify.Builder.Tests/ParagraphOptionsTests.cs`

**Interfaces:**
- Produces: `public sealed class ParagraphOptions { SpaceBefore(Length); SpaceAfter(Length); KeepWithNext(bool value = true); KeepLinesTogether(bool value = true) }` (each returns `ParagraphOptions`).
- Produces: `BlockComposer.Paragraph(ParagraphStyleKey? style, string text, Action<ParagraphOptions> options)`, `(ParagraphStyleKey? style, TemplatePath value, Action<ParagraphOptions> options)`, `(ParagraphStyleKey? style, Action<InlineComposer> content, Action<ParagraphOptions> options)`.
- Produces: `internal sealed record ParagraphOverrides(Length? SpaceBefore, Length? SpaceAfter, bool? KeepWithNext, bool? KeepLinesTogether) { bool IsEmpty }`; `ParagraphBlock(..., ParagraphOverrides? Options = null)` (null when the lambda set nothing).

- [ ] **Step 1: Write the failing tests** (`ParagraphOptionsTests`, both formats via `Formats` theory data)
  - `Options_AreWrittenAsDirectParagraphProperties`: DOCX `w:pPr` of the paragraph holds `w:pStyle`, `w:keepNext`, `w:spacing w:before="140"` (7 pt) and no `w:after`; ODT paragraph's automatic style has `style:parent-style-name` = the named style, `fo:keep-with-next="always"`, `fo:margin-top="7pt"` **and** `fo:margin-bottom` equal to the named style's space after (set it to 4 pt in the sheet).
  - `Options_SurviveStyleInheritance` (Review Focus 1): unstyled paragraph with options in a table whose style sets `ParagraphStyle` → written with the inherited style and the options.
  - `Odt_RightTabAndOptions_ShareOneAutomaticStyle` (Review Focus 2): the automatic style has the tab stop and `fo:keep-with-next`.
  - `EmptyOptions_BuildLikeNoOptions`: `p => { }` builds byte-identical to the overload without options.
  - `NegativeSpace_Throws`: `SpaceBefore(-1.Pt())` → `ArgumentOutOfRangeException`.
  - `Json_ParagraphOptions_RoundTrip`: import `{"style":"Label","paragraph":"x","spaceBefore":"7pt","keepWithNext":true}`; `BuilderHarness.AssertInvariants` passes; export writes those keys.
  - `LibreOffice_SpaceBeforeMovesTheParagraph` (LibreOffice trait): two paragraphs, the second with `SpaceBefore(20.Pt())`; in the PDF the gap between their baselines is the style's gap + 20 pt ± 1 pt in both formats (use `BoxRuleTests`' PDF helpers pattern; extract a shared helper only if needed).
- [ ] **Step 2: Run, expect compile failure / FAIL.** `dotnet test tests/TriasDev.Templify.Builder.Tests --filter "FullyQualifiedName~ParagraphOptionsTests&Category!=LibreOffice"`
- [ ] **Step 3: Implement.** DOCX: CT_PPrBase order (`pStyle`, `keepNext`, `keepLines`, `numPr`, `tabs`, `spacing`); ODT: one automatic style per signature (parent, options, tab position), margin pair resolved through the paragraph style chain (`StyleSheet` lookup of `SpaceBefore`/`SpaceAfter` along `BasedOn`, default 0). JSON keys on the paragraph block: `spaceBefore`, `spaceAfter`, `keepWithNext`, `keepLinesTogether`; export uses object form when options are present.
- [ ] **Step 4: Run Step 2's command and the LibreOffice test (`--filter "FullyQualifiedName~ParagraphOptionsTests"`). Expected: all PASS, 0 skipped.**
- [ ] **Step 5: apisync, format, commit** `feat(builder): paragraph layout options (#296)`.

### Task 2: Spacer block

**Files:** `Model/DocumentModel.cs` (`SpacerBlock(Length Height)`), `BlockComposer.cs`, both writers, `Writers/Spacers.cs` (`IsParagraph` includes `SpacerBlock`), JSON import/export, `Model` walkers if they switch on block types (grep `RuleBlock` and add `SpacerBlock` next to it everywhere). Test: `SpacerTests.cs`.

**Interfaces:** Produces `BlockComposer Spacer(Length height)` (> 0 and ≤ 72 pt, else `ArgumentOutOfRangeException`); JSON `{"spacer": "14pt"}`.

- [ ] **Step 1: Failing tests:** `Spacer_IsAnEmptyParagraphOfExactHeight` (DOCX: no `w:pStyle`, `w:spacing before=0 after=0 line=280 lineRule=exact`; ODT: automatic style, margins 0, `fo:line-height="14pt"`); `Spacer_OutOfRange_Throws` (0 and 73 pt); `Json_Spacer_RoundTrip` (AssertInvariants); `Spacer_EndsACellAsAParagraph` (cell `[Table, Spacer]` gets no Template Spacer); `LibreOffice_SpacerHeight` (gap between two paragraphs around a 14 pt spacer is 14 pt ± 1 pt larger than without).
- [ ] **Step 2: Run, expect FAIL.** `--filter "FullyQualifiedName~SpacerTests"`
- [ ] **Step 3: Implement** as specified in the spec ("Writers → Spacer"); ODT spacer style shared per height.
- [ ] **Step 4: Run, expect PASS** (incl. LibreOffice).
- [ ] **Step 5: apisync, format, commit** `feat(builder): spacer block (#296)`.

### Task 3: Short rule and paragraph-style bottom border

**Files:** `Model/DocumentModel.cs` (`RuleBlock` + `Length? Width`), `Model/StyleDefinitions.cs` (`ParagraphProperties.BorderBottom: BorderLine?`, `BorderBottomSpace: Length?`), `BlockComposer.cs`, `Styles/StyleSheetComposer.cs`, both writers (`RuleParagraph`/`RuleStyle`, style parts), `Tables.cs` `TableLayout.Check` (rule wider than its frame), JSON import/export. Test: `RuleBorderTests.cs`.

**Interfaces:** `BlockComposer Rule(Length thickness, Color color, Length spaceAbove, Length spaceBelow, Length width)`; `ParagraphStyleComposer BorderBottom(Length width, Color color, Length space)` (width rule as for `Rule`: > 0, ≤ 6 pt; space ≥ 0). JSON rule `"width"`; paragraph style `"borderBottom"` (line string), `"borderBottomSpace"`.

- [ ] **Step 1: Failing tests:** `ShortRule_IndentsTheEnd` (frame 170 mm in A4 default → DOCX `w:ind w:right` = twips(frame − 12 mm); ODT `fo:margin-right`); `ShortRule_WiderThanFrame_IsABuildError` (reuse the code `TableLayout.Check` uses for too-wide tables, message names the rule); `StyleBorderBottom_IsWritten` (DOCX style `w:pBdr/w:bottom w:sz=6 w:space=3`; ODT style `fo:border-bottom="0.75pt solid #…"`, `fo:padding-bottom="3pt"`); `Json_RuleWidthAndBorderBottom_RoundTrip`; `LibreOffice_ShortRuleEndsAtItsWidth` (render to PNG or PDF and check the line's x-extent; if no helper exists, assert via the PDF drawing operators the line length 12 mm ± 0.5 mm).
- [ ] **Step 2–4:** run `--filter "FullyQualifiedName~RuleBorderTests"` FAIL → implement → PASS.
- [ ] **Step 5: commit** `feat(builder): short rule and paragraph-style bottom border (#296)`.

### Task 4: Per-side padding

**Files:** `Model/DocumentModel.cs` (`internal sealed record Insets(Length Top, Length Right, Length Bottom, Length Left)`; `TableStyleDefinition.Padding: Insets` replaces `PaddingVertical`/`PaddingHorizontal`; `BoxStyleDefinition.Padding: Insets`; `TableCellModel.Padding: Insets?`), `Tables.cs` (`CellComposer.Padding`, `TableStyleComposer.CellPadding` overload, `TableLayout.CellFrame` takes left+right, `TableLayout.Check`), `Boxes.cs`, both writers, JSON (`Padding` helper accepts 1–4 values; cell `"padding"`), export shortest CSS form. Test: `PaddingTests.cs`.

**Interfaces:** `CellComposer Padding(Length top, Length right, Length bottom, Length left)`; `TableStyleComposer CellPadding(Length top, Length right, Length bottom, Length left)`; `BoxStyleComposer Padding(Length top, Length right, Length bottom, Length left)`. Existing symmetric overloads stay and map to `Insets`.

- [ ] **Step 1: Failing tests:** `TableStylePadding_PerSide` (DOCX `tblCellMar` top/left/bottom/right = 160/120/180/120 twips; ODT cell style four paddings); `CellPadding_OverridesTheTableStyle` (DOCX `tcMar`; ODT that cell's style only); `BoxPadding_PerSide`; `CellFrame_UsesTheCellsOwnPadding` (a right tab in that cell → DOCX tab position = cell width − left − right); `CellPadding_WiderThanColumn_IsABuildError` (Review Focus 3); `Json_Padding_FourValues_RoundTrip` (`"8pt 6pt 9pt"` and `"8pt 6pt 9pt 6pt"` both accepted; export writes `"8pt 6pt 9pt"`); `LibreOffice_PaddingTopAndBottomDiffer` (text top offset in a box with 12/6 pt padding differs from 6/12 pt by 6 pt ± 1).
- [ ] **Step 2–4:** `--filter "FullyQualifiedName~PaddingTests"` FAIL → implement → PASS; then the whole builder suite (existing box/table tests must stay byte-identical).
- [ ] **Step 5: commit** `feat(builder): per-side padding for cells, tables and boxes (#296)`.

### Task 5: Per-side borders

**Files:** Create `src/TriasDev.Templify.Builder/Sides.cs` (`[Flags] public enum Sides { None = 0, Top = 1, Right = 2, Bottom = 4, Left = 8, All = 15 }`). Modify model (`TableStyleDefinition.Outer` → `OuterTop`, `OuterRight`, `OuterBottom`, `OuterLeft`; `BoxStyleDefinition.AsTableStyle` sets all four; `TableCellModel.Borders: CellBorders?` with four nullable `BorderLine`s), `Tables.cs`, both writers (DOCX `tblBorders` per side, `tcBorders` merging own lines with the header rule — own wins; ODT edge lines: own line replaces the computed one on that side), JSON (`outerBorder` and cell `border`: string or `{"top"…}` object). Test: `BorderTests.cs`.

**Interfaces:** `CellComposer Border(Sides sides, Length width, Color color)` (`Sides.None` → `ArgumentException`; repeated calls merge per side, last wins); `TableStyleComposer OuterBorder(Sides sides, Length width, Color color)`; existing `OuterBorder(Length, Color)` = `Sides.All`.

- [ ] **Step 1: Failing tests:** `TableTopRuleOnly` (DOCX `tblBorders` top single, left/right/bottom nil; ODT first row cells `fo:border-top` line, last row `fo:border-bottom="none"`); `CellLeftBorder` (only that cell's left); `CellFrameOfItsOwn` (`Sides.All` on a middle cell); `HeaderCellOwnBottom_WinsOverHeaderRule` (Review Focus 4); `CellBorder_InRowLoop_IsKeptOnClones` (fill 3 items; all 3 DOCX cells carry `tcBorders/left`); `Json_Borders_RoundTrip` (string and object forms; export string when four equal); `Sides_None_Throws`; `LibreOffice_CellBorderIsDrawn` (PDF has a vertical line at the cell's left edge ± 1 pt).
- [ ] **Step 2–4:** `--filter "FullyQualifiedName~BorderTests"` FAIL → implement → PASS; whole builder suite stays green and byte-identical for existing definitions.
- [ ] **Step 5: commit** `feat(builder): per-side borders for cells and table styles (#296)`.

### Task 6: Table indent and space before

**Files:** model (`TableBlock.Indent: Length?`, `TableBlock.SpaceBefore: Length?`), `Tables.cs` (`TableComposer.Indent`, `TableComposer.SpaceBefore`; `TableLayout.Resolve`/`Check` with frame − indent), both writers, JSON table block keys `indent`, `spaceBefore`. Test: `TableIndentTests.cs`.

**Interfaces:** `TableComposer Indent(Length indent)` (≥ 0, < frame checked at build: build error with the existing too-wide code); `TableComposer SpaceBefore(Length space)` (≥ 0).

- [ ] **Step 1: Failing tests:** `Indent_NarrowsTheColumns` (relative columns sum to frame − 6 mm; DOCX `tblInd w:w=340 w:type=dxa`; ODT `fo:margin-left="6mm"` or its pt equivalent as the writer formats lengths); `Indent_NotSmallerThanFrame_IsABuildError`; `SpaceBefore_DocxParagraphBefore_OdtMarginTop` (DOCX a paragraph before the table with `w:spacing w:before`; ODT `fo:margin-top`); `Json_IndentSpaceBefore_RoundTrip`; `LibreOffice_IndentMovesTheText` (first cell text starts 6 mm (17 pt) ± 1.5 pt further right than without indent, both formats — this test decides the DOCX `tblInd` semantics; if DOCX is off by the cell padding, add the padding as Word's compatibility mode needs and note it in a code comment).
- [ ] **Step 2–4:** `--filter "FullyQualifiedName~TableIndentTests"` FAIL → implement → PASS.
- [ ] **Step 5: commit** `feat(builder): table indent and space before (#296)`.

### Task 7: No stacked spacer paragraphs (F13)

**Files:** `Writers/Spacers.cs` (`AtCellEnd`, `AtPartEnd`, `Used`), callers in both writers. Test: `SpacerStackingTests.cs`; update existing expectations that counted spacers.

**Interfaces:** `Spacers.AtCellEnd(blocks, rawIsParagraph)` = the flattened content's last element is a table / raw table, or `MayBeEmpty(blocks)`; `Spacers.AtPartEnd` removed (callers drop it); new `internal static bool MayBeEmpty(IReadOnlyList<Block> blocks)` — true when every top-level block can be removed by filling (loop; conditional without else or with an empty or may-be-empty branch; component and list recursed).

- [ ] **Step 1: Failing tests:** `BoxEndingWithConditional_HasOneSpacerAfterFilling` (box content `[Table, If(c, [P])]`, filled with c=false: exactly one Template Spacer after the table, both formats); `PartEndingWithConditionalAfterTable_HasOneSpacer`; `CellOnlyConditional_StillEndsWithAParagraph` (Review Focus 5: cell `[If(c,[P])]`, c=false → the cell has a paragraph, package valid); `CellEndingWithTable_StillGetsItsSpacer`; LibreOffice: `LibreOffice_BoxHeightDoesNotGrowBySpacers` (box with trailing conditional false vs. the same box without the conditional: heights equal ± 1.5 pt).
- [ ] **Step 2: Run, expect FAIL** `--filter "FullyQualifiedName~SpacerStackingTests"`.
- [ ] **Step 3: Implement**; update existing tests whose expected spacer counts change (each change must be a removed stacked spacer — list them in the commit message body).
- [ ] **Step 4: Whole builder suite + LibreOffice category, PASS, 0 skipped.**
- [ ] **Step 5: commit** `fix(builder): one spacer paragraph per position (#296)`.

### Task 8: Docs, sample, full check

**Files:** `docs/for-developers/template-builder.md` (vocabulary: paragraph options, spacer, rule width, style bottom border, padding/border per side, table indent and space before; JSON keys; support matrix; "named styles" rule now with the four layout options), `docs/superpowers/specs/2026-11-25-template-builder-design.md` 2.3 (one amendment line pointing to this design), `src/TriasDev.Templify.Builder/README.md` if it lists the vocabulary, the sample (`samples/…` order confirmation) uses at least `KeepWithNext` and a per-side cell border so `SampleTests` cover them.

- [ ] **Step 1:** update docs and sample; regenerate sample expectations if `SampleTests` compare outputs.
- [ ] **Step 2:** `$S/check.sh /Users/vaceslavustinov/Documents/work/triasdev/templify-fmt-296` → `ALL CHECKS PASSED`.
- [ ] **Step 3: commit** `docs(builder): formatting options (#296)`.
