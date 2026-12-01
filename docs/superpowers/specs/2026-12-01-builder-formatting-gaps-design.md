# Builder: formatting gaps (#296) — design

Issue #296 (epic #261, phase 4 follow-up). Found by porting a real-world template end to end (#292): every deviation
from a style had to be a style of its own (17 of 37 paragraph styles existed only for that), cell and table geometry was
symmetric only, a short rule needed a one-cell table, and boxes ending with conditionals grew by stacked spacer
paragraphs.

The maintainer opted out of design checkpoints for this follow-up ("сразу принимаю решение от ревьюера"); the calls
below are the implementer's and are listed as such.

## Goals

1. **Paragraph layout options** on one paragraph: space before, space after, keep with next, keep lines together.
2. **Spacer** block: vertical space of a given height without a style.
3. **Short rule** (`Rule` with a width) and a **bottom border on a paragraph style** (running heads).
4. **Per-side padding**: cell, table style, box style.
5. **Per-side borders**: one cell (one side or a frame of its own), the outer edges of a table style per side (a rule
   only above a table).
6. **Table indent** and **space before a table**.
7. **No stacked spacer paragraphs** (F13): one per position.

Every construct is in C#, in the model, in both writers, in JSON import and export (the byte-identical round trip C# →
JSON → import → build stays), in the docs and support matrix, and has a LibreOffice round-trip test (admission rule,
builder design 2.4).

## Non-goals

- Vertical merge, text direction, row height (the port did not need them).
- Direct character formatting, direct alignment or indents on a paragraph: those stay style-only.
- Removing a table style's line on one cell side ("no border"); only adding a line of the cell's own.
- Per-side borders on a box style (the port needed per-side padding only).
- A paragraph style's top/left/right borders (only bottom: the port's running head).

## Approaches for paragraph options (the policy question)

The builder design (2.3) says paragraph and character formatting come from named styles, never direct formatting. The
port showed the cost: copies of styles that differ in one spacing or in "keep with next" make the style list of a
downloaded template almost twice as long as the design has — the opposite of the editability the rule protects.

1. **Direct paragraph properties for four layout options — chosen.** Space before, space after, keep with next and keep
   lines together may be set on one paragraph; they are written as direct paragraph properties (DOCX `w:pPr`, ODT an
   automatic paragraph style whose parent is the named style). Text formatting, alignment and indents stay in named
   styles. In Word and LibreOffice a user sees the named style and a visible paragraph override, which is how people
   format by hand anyway. The builder already writes rules and table space this way.
2. Automatic derived named styles ("Table Label + 7 pt above") — rejected: the style list grows exactly as before, only
   without the author typing it.
3. Styles only, plus `Spacer` — rejected: the "keep with next" copies remain.

The builder design's rule 2.3 is amended accordingly (docs).

## Design

### C# surface (all additive; builder is unreleased)

```csharp
// paragraph options: three overloads with a nullable style (null = the inherited style)
c.Paragraph(Styles.TableLabel, "Label", p => p.SpaceBefore(7.Pt()).KeepWithNext());
c.Paragraph(Styles.TableValue, order.Total, p => p.KeepLinesTogether());
c.Paragraph(null, x => x.Text("…"), p => p.SpaceAfter(3.Pt()));

c.Spacer(14.Pt());                                            // > 0 and at most 72 pt

c.Rule(1.5.Pt(), ink, Length.Zero, 14.Pt(), 12.Mm());         // width: > 0, at most the frame (build error otherwise)
s.Paragraph(RunHead, p => p.BorderBottom(0.75.Pt(), line, 3.Pt()));   // width, colour, space between text and line

[Flags] public enum Sides { None = 0, Top = 1, Right = 2, Bottom = 4, Left = 8, All = 15 }
cell.Border(Sides.Left, 0.75.Pt(), theme.Line);
cell.Padding(8.Pt(), 6.Pt(), 9.Pt(), 6.Pt());                 // top, right, bottom, left
s.Table(Marked, t => t.OuterBorder(Sides.Top, 0.75.Pt(), line).RowRule(0.5.Pt(), hairline));
s.Table(Key, t => t.CellPadding(8.Pt(), 6.Pt(), 9.Pt(), 6.Pt()));
s.Box(Panel, b => b.Padding(12.Pt(), 12.Pt(), 6.Pt(), 12.Pt()));
table.Indent(6.Mm()).SpaceBefore(17.Pt());
```

- `ParagraphOptions`: `SpaceBefore(Length)`, `SpaceAfter(Length)` (not negative), `KeepWithNext(bool = true)`,
  `KeepLinesTogether(bool = true)`; an option set twice keeps the last value; an empty options lambda is no options.
- A cell's own line on a side replaces the table style's line on that side of that cell. On an edge shared with a
  neighbour both formats draw the wider line (Word's conflict rule, ODF's collapsing model) — documented.
- A cell's padding replaces the table style's padding for that cell; the cell's content frame (images, right tabs,
  nested tables) uses the cell's own left and right padding.
- The table indent narrows the frame the columns are resolved in; columns that do not fit are the existing build error.

### JSON

- Paragraph block: `{"style": "TableLabel", "paragraph": "Label", "spaceBefore": "7pt", "keepWithNext": true}` —
  `spaceBefore`, `spaceAfter`, `keepWithNext`, `keepLinesTogether` next to `paragraph`. A paragraph with options is
  exported in object form.
- `{"spacer": "14pt"}`.
- `{"rule": {"line": "1.5pt $ink", "spaceBelow": "14pt", "width": "12mm"}}`.
- Paragraph style: `"borderBottom": "0.75pt $line"`, `"borderBottomSpace": "3pt"`.
- Padding (`cellPadding`, box `padding`, cell `padding`): the CSS shorthand with one, two, three or four values; the
  symmetric-only restriction is removed. Export writes the shortest form.
- Borders per side (`outerBorder` in a table style, `border` on a cell): a line string for all four sides, or an object
  `{"top": "0.75pt $line", "left": …}` with the sides that are set. Export writes the string when all four are equal.
- Table block: `"indent"`, `"spaceBefore"` next to `"spaceAfter"`.

### Writers

- **DOCX** paragraph options in `w:pPr` in schema order (`keepNext`, `keepLines` after `pStyle`; `spacing` with only
  the attributes set). ODT: one automatic paragraph style per distinct (parent, options, right tab) combination; when
  either spacing is set it writes both `fo:margin-top` and `fo:margin-bottom`, the other one resolved through the style
  chain (LibreOffice reads both as one item; #298 F10).
- **Spacer**: DOCX an unstyled paragraph with `spacing before=0 after=0 line=<height> lineRule=exact`; ODT an
  automatic paragraph style with margins 0 and a fixed `fo:line-height`.
- **Short rule**: the rule paragraph gets an end indent of frame − width (DOCX `w:ind w:right`, ODT `fo:margin-right`).
- **Paragraph style bottom border**: DOCX `w:pBdr/w:bottom` with `w:space` in points; ODT `fo:border-bottom` and
  `fo:padding-bottom`.
- **Per-side padding**: DOCX `tblCellMar` per side and `tcMar` for a cell's own; ODT the cell style's four paddings.
- **Per-side borders**: DOCX `tblBorders` per side and `tcBorders` for a cell's own (merged with the header rule);
  ODT the cell's edge lines.
- **Indent**: DOCX `tblInd` (dxa); ODT `fo:margin-left` on the table. Its LibreOffice round trip must show the same
  position in both formats (Word's `tblInd` meaning differs by compatibility mode — check against what the builder
  writes in `settings.xml`).
- **Space before a table**: DOCX a 1 pt paragraph before the table carrying the space (as space after is done today);
  ODT `fo:margin-top` on the table.

### Spacer paragraphs (F13)

Today a container gets a 1 pt "Template Spacer" paragraph after every table that a marker follows, and another one at the
end of a cell or part that may end with a table. After the markers are removed these stack. Since every table that a
marker follows already has a spacer, a container can end with a table after filling only when the table is the last
element as written. New rule:

- after a table that a marker follows: unchanged;
- at the end of a cell: only when the written content ends with a table (or raw table), or when everything in it may be
  removed by filling (a loop, or a conditional without an else, or one with an empty branch);
- at the end of a part: never (a part ending with a written table already gets its closing paragraph from the writer;
  one ending with markers had its spacer after the table).

`Spacers.Used` follows the same rule.

## Constraints

- Builder only, on `feature/builder`; core library untouched.
- `PublicAPI.Unshipped.txt` of the builder updated; no change to the core public API.
- Byte-identical round trip and the existing build outputs of definitions that use none of the new options stay
  byte-identical (except the F13 change, which removes spacer paragraphs — expected test updates).
- Docs: `docs/for-developers/template-builder.md` (vocabulary, JSON, support matrix), builder design 2.3 amended.

## Left to the builder (implementer's calls, recorded in the plan)

Names of internal model types, the split into tasks, the exact validation messages, the upper limit of `Spacer` (72 pt
chosen), and whether `Sides.None` is rejected (it is: an argument error).
