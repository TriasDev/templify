// Copyright (c) 2026 TriasDev GmbH & Co. KG
// Licensed under the MIT License. See LICENSE file in the project root for full license information.

namespace TriasDev.Templify.Builder.Json;

/// <summary>What a key of a JSON construct takes.</summary>
internal enum ValueKind
{
    /// <summary>Literal text.</summary>
    Text,

    /// <summary>Text with placeholders <c>{{path}}</c>, expressions <c>{{(condition):format}}</c> and text keys <c>[[key]]</c>.</summary>
    Template,

    /// <summary>A number.</summary>
    Number,

    /// <summary>A whole number.</summary>
    Integer,

    /// <summary><c>true</c> only: the key names the construct.</summary>
    True,

    /// <summary><c>true</c> or <c>false</c>.</summary>
    Boolean,

    /// <summary>A length with a unit: <c>"6pt"</c>, <c>"10mm"</c>, <c>"2cm"</c>, <c>"0.5in"</c>.</summary>
    Length,

    /// <summary>A colour: <c>"#1F4E79"</c> or a theme token <c>"$accent"</c>.</summary>
    Color,

    /// <summary>A line: thickness and colour, <c>"0.5pt #D4D4D4"</c>.</summary>
    Line,

    /// <summary>A line for all sides, or an object with <c>top</c>, <c>right</c>, <c>bottom</c>, <c>left</c>.</summary>
    Edges,

    /// <summary>One to four lengths in CSS order: <c>"6pt"</c>, <c>"6pt 8pt"</c>, <c>"8pt 6pt 9pt 6pt"</c>.</summary>
    Padding,

    /// <summary>A page size: <c>"A4"</c>, <c>"A5"</c>, <c>"Letter"</c>, <c>"Legal"</c>, or <c>{ "width", "height" }</c>.</summary>
    PageSize,

    /// <summary>Two lengths: header and footer distance.</summary>
    TwoLengths,

    /// <summary>A font family, a theme token <c>"$body"</c>, or <c>{ "family", "embedded" }</c>.</summary>
    Font,

    /// <summary>A condition in Templify's syntax, or <c>{ "raw", "uses" }</c>.</summary>
    Condition,

    /// <summary>A data path: <c>"order.lines"</c>, <c>"line.amount"</c>.</summary>
    Path,

    /// <summary>A name: letters, digits, <c>_</c>.</summary>
    Name,

    /// <summary>A value format: <c>date:…</c>, <c>number:…</c>, <c>currency</c>, <c>yesno</c>, …</summary>
    Format,

    /// <summary>The id of a style the definition's style sheet defines.</summary>
    StyleId,

    /// <summary>A list of blocks.</summary>
    Blocks,

    /// <summary>A list of blocks, or <c>"none"</c>.</summary>
    BlocksOrNone,

    /// <summary>A string (one paragraph), or a list of blocks.</summary>
    BlocksOrText,

    /// <summary>A string, or a list of inlines.</summary>
    Inlines,

    /// <summary>A string, or a list of text inlines (text, styled text, nested if).</summary>
    TextInlines,

    /// <summary>A list of row items.</summary>
    Rows,

    /// <summary>A list of cells.</summary>
    Cells,

    /// <summary>A list of list items.</summary>
    Items,

    /// <summary>A list of <c>{ "if", "then" }</c> branches.</summary>
    Branches,

    /// <summary>A list of columns: a number is a relative weight, a length a fixed width.</summary>
    Columns,

    /// <summary>An object whose members are named by the author (styles by id, texts by key, …).</summary>
    Map,

    /// <summary>A list of objects described elsewhere.</summary>
    List,

    /// <summary>An object described elsewhere.</summary>
    Object,
}

/// <summary>A key of a JSON construct.</summary>
internal sealed record VocabularyKey(string Name, ValueKind Kind, bool Required, string Description, string? Construct = null);

/// <summary>
/// A JSON construct: where it is written (<see cref="Group"/>), the key that identifies it among its siblings
/// (<see cref="Discriminator"/>; null for a construct that is a whole value), its keys and an example.
/// </summary>
internal sealed record Construct(string Name, string Group, string? Discriminator, IReadOnlyList<VocabularyKey> Keys, string Description, string Example);

/// <summary>
/// The JSON definition format as data: what an agent needs to know before editing, and what the JSON Schema is made of.
/// A test cross-checks every construct against the reader (its example imports; its keys are the reader's "allowed here"
/// list), so this table cannot drift from what <see cref="TemplateJson.Import"/> accepts.
/// </summary>
internal static class JsonVocabulary
{
    private static VocabularyKey K(string name, ValueKind kind, string description, bool required = false, string? construct = null) =>
        new VocabularyKey(name, kind, required, description, construct);

    /// <summary>Gets every construct, in the order a definition is read.</summary>
    public static IReadOnlyList<Construct> All { get; } =
    [
        // ── root ──────────────────────────────────────────────────────────────
        new Construct("definition", "root", null,
        [
            K("$schema", ValueKind.Text, "Optional URI of the JSON Schema, for editors."),
            K("templifyDefinition", ValueKind.Integer, "The format version: 1.", required: true),
            K("identity", ValueKind.Object, "{ \"id\": \"order-confirmation\", \"version\": 1 }: the template's id and the definition's version.", required: true),
            K("texts", ValueKind.Map, "Translatable texts: { \"title\": { \"de\": \"…\", \"en\": \"…\" } }, used as [[title]] in any text."),
            K("assets", ValueKind.Map, "Images by name: { \"logo\": \"sha256:…\" }; the bytes come with the import."),
            K("theme", ValueKind.Object, "Colour and font tokens used as $name.", construct: "theme"),
            K("properties", ValueKind.Object, "Document properties.", construct: "properties"),
            K("styles", ValueKind.Object, "The style sheet.", construct: "styles"),
            K("page", ValueKind.Object, "Page size, margins, header and footer.", construct: "page"),
            K("content", ValueKind.Blocks, "The document body."),
            K("components", ValueKind.Object, "Reserved for components defined inside a definition (a later version); not allowed yet."),
        ],
        "A template definition. Only templifyDefinition, identity and content are needed.",
        """{ "templifyDefinition": 1, "identity": { "id": "example", "version": 1 }, "content": [ "Hello {{customer.name}}" ] }"""),

        new Construct("properties", "root", null,
        [
            K("title", ValueKind.Template, "Document title."),
            K("author", ValueKind.Template, "Author."),
            K("subject", ValueKind.Template, "Subject."),
        ],
        "Standard document properties.",
        """{ "title": "[[title]]", "author": "Example Trading" }"""),

        new Construct("theme", "root", null,
        [
            K("colors", ValueKind.Map, "Colour tokens: { \"accent\": \"#1F4E79\" }, used as \"$accent\"."),
            K("fonts", ValueKind.Map, "Font tokens: { \"body\": \"Liberation Sans\" } or an embedded font { \"body\": { \"family\", \"embedded\" } }, used as \"$body\"."),
        ],
        "Named colours and fonts; the host may override them per customer.",
        """{ "colors": { "accent": "#1F4E79" }, "fonts": { "body": "Liberation Sans" } }"""),

        new Construct("font", "root", null,
        [
            K("family", ValueKind.Text, "The family name.", required: true),
            K("embedded", ValueKind.Name, "The asset holding the font file (TrueType or OpenType).", required: true),
        ],
        "A font embedded in the document, where a font is expected (defaults, styles, theme fonts); a plain family name is not embedded.",
        """{ "family": "Templify Embed Test", "embedded": "bodyFont" }"""),

        // ── styles ────────────────────────────────────────────────────────────
        new Construct("styles", "style", null,
        [
            K("defaults", ValueKind.Object, "Default font, size, colour and paragraph style.", construct: "defaults"),
            K("paragraph", ValueKind.Map, "Paragraph styles by id.", construct: "paragraphStyle"),
            K("character", ValueKind.Map, "Character styles by id.", construct: "characterStyle"),
            K("table", ValueKind.Map, "Table styles by id.", construct: "tableStyle"),
            K("box", ValueKind.Map, "Box styles by id.", construct: "boxStyle"),
            K("list", ValueKind.Map, "Bullet list styles by id.", construct: "listStyle"),
        ],
        "The style sheet. Formatting comes from named styles; a paragraph may only add space before/after and keep options.",
        """{ "paragraph": { "Body": { "name": "Body Copy", "spaceAfter": "6pt" } } }"""),

        new Construct("defaults", "style", null,
        [
            K("font", ValueKind.Font, "Default font."),
            K("size", ValueKind.Length, "Default font size."),
            K("color", ValueKind.Color, "Default text colour."),
            K("paragraphStyle", ValueKind.StyleId, "The paragraph style of paragraphs without one."),
        ],
        "Document defaults.",
        """{ "font": "Liberation Sans", "size": "10pt", "paragraphStyle": "Body" }"""),

        new Construct("paragraphStyle", "style", null,
        [
            K("name", ValueKind.Text, "Display name in Word and LibreOffice (unique, no comma)."),
            K("basedOn", ValueKind.StyleId, "The parent paragraph style."),
            K("next", ValueKind.StyleId, "The style of the next paragraph when typing in Word."),
            K("font", ValueKind.Font, "Font."),
            K("size", ValueKind.Length, "Font size."),
            K("color", ValueKind.Color, "Text colour."),
            K("bold", ValueKind.Boolean, "Bold."),
            K("italic", ValueKind.Boolean, "Italic."),
            K("spaceBefore", ValueKind.Length, "Space above."),
            K("spaceAfter", ValueKind.Length, "Space below."),
            K("lineSpacing", ValueKind.Number, "Line spacing as a multiple (1.15)."),
            K("lineHeight", ValueKind.Length, "Exact line height."),
            K("minimumLineHeight", ValueKind.Length, "Minimum line height."),
            K("alignment", ValueKind.Name, "start, center, end or justify."),
            K("indentStart", ValueKind.Length, "Start indent."),
            K("indentEnd", ValueKind.Length, "End indent."),
            K("firstLineIndent", ValueKind.Length, "First-line indent; negative for a hanging indent."),
            K("keepWithNext", ValueKind.Boolean, "Keep on the page of the next paragraph."),
            K("keepLinesTogether", ValueKind.Boolean, "Keep the lines on one page."),
            K("outlineLevel", ValueKind.Integer, "Makes it a heading of this level (1–9), listed by a table of contents."),
            K("borderBottom", ValueKind.Line, "A line under the paragraph."),
            K("borderBottomSpace", ValueKind.Length, "Space between the text and borderBottom (0–31 pt)."),
        ],
        "A paragraph style, under styles.paragraph by its id.",
        """{ "name": "Section Heading", "basedOn": "Body", "size": "13pt", "bold": true, "keepWithNext": true, "outlineLevel": 1 }"""),

        new Construct("characterStyle", "style", null,
        [
            K("name", ValueKind.Text, "Display name."),
            K("basedOn", ValueKind.StyleId, "The parent character style."),
            K("font", ValueKind.Font, "Font."),
            K("size", ValueKind.Length, "Font size."),
            K("color", ValueKind.Color, "Text colour."),
            K("bold", ValueKind.Boolean, "Bold."),
            K("italic", ValueKind.Boolean, "Italic."),
        ],
        "A character style, under styles.character by its id; used by styled text inlines.",
        """{ "name": "Emphasis", "italic": true }"""),

        new Construct("tableStyle", "style", null,
        [
            K("outerBorder", ValueKind.Edges, "Lines around the table, all sides or per side."),
            K("rowRule", ValueKind.Line, "Line between rows."),
            K("columnRule", ValueKind.Line, "Line between columns."),
            K("headerRule", ValueKind.Line, "Line under the header rows."),
            K("headerBackground", ValueKind.Color, "Background of header rows."),
            K("cellPadding", ValueKind.Padding, "Space inside cells."),
            K("paragraphStyle", ValueKind.StyleId, "Paragraph style of body cells."),
            K("headerParagraphStyle", ValueKind.StyleId, "Paragraph style of header cells."),
        ],
        "A table style, under styles.table by its id.",
        """{ "rowRule": "0.5pt #D4D4D4", "headerRule": "1pt $accent", "cellPadding": "3pt 5pt", "paragraphStyle": "Body" }"""),

        new Construct("boxStyle", "style", null,
        [
            K("border", ValueKind.Line, "Frame line."),
            K("background", ValueKind.Color, "Background."),
            K("padding", ValueKind.Padding, "Space inside the frame."),
            K("spaceAfter", ValueKind.Length, "Space after the box."),
        ],
        "A box style, under styles.box by its id.",
        """{ "border": "0.75pt #96C6A8", "background": "#EFF6F1", "padding": "6pt 8pt" }"""),

        new Construct("listStyle", "style", null,
        [
            K("itemStyle", ValueKind.StyleId, "Paragraph style of the items."),
            K("levels", ValueKind.List, "The levels.", construct: "listLevel"),
        ],
        "A bullet list style, under styles.list by its id.",
        """{ "itemStyle": "Body", "levels": [ { "level": 0, "bullet": "•", "indent": "6mm", "hanging": "4mm" } ] }"""),

        new Construct("listLevel", "style", null,
        [
            K("level", ValueKind.Integer, "0 to 8; 0 when left out."),
            K("bullet", ValueKind.Text, "The bullet character.", required: true),
            K("indent", ValueKind.Length, "Text indent.", required: true),
            K("hanging", ValueKind.Length, "How far the bullet hangs left of the text.", required: true),
        ],
        "One level of a list style.",
        """{ "level": 1, "bullet": "–", "indent": "12mm", "hanging": "4mm" }"""),

        new Construct("edges", "style", null,
        [
            K("top", ValueKind.Line, "Top line."),
            K("right", ValueKind.Line, "Right line."),
            K("bottom", ValueKind.Line, "Bottom line."),
            K("left", ValueKind.Line, "Left line."),
        ],
        "Lines per side, where a line for all sides is also accepted (a table style's outerBorder, a cell's border).",
        """{ "top": "0.75pt $accent" }"""),

        // ── page ──────────────────────────────────────────────────────────────
        new Construct("page", "page", null,
        [
            K("size", ValueKind.PageSize, "Page size; A4 when left out."),
            K("margins", ValueKind.Padding, "Page edge to body text; 25mm on all sides when left out."),
            K("headerFooterDistance", ValueKind.TwoLengths, "Page edge to header and to footer: \"12.5mm 12.5mm\"."),
            K("header", ValueKind.Blocks, "Header of every page."),
            K("footer", ValueKind.Blocks, "Footer of every page."),
            K("firstPage", ValueKind.Object, "A different first page.", construct: "firstPage"),
        ],
        "The page setup.",
        """{ "size": "A4", "margins": "25mm 20mm", "footer": [ "[[footer]]" ] }"""),

        new Construct("pageSize", "page", null,
        [
            K("width", ValueKind.Length, "Width.", required: true),
            K("height", ValueKind.Length, "Height.", required: true),
        ],
        "A page size of its own.",
        """{ "width": "210mm", "height": "297mm" }"""),

        new Construct("firstPage", "page", null,
        [
            K("header", ValueKind.BlocksOrNone, "Header of the first page; \"none\" for none."),
            K("footer", ValueKind.BlocksOrNone, "Footer of the first page; \"none\" for none."),
        ],
        "The first page's header and footer.",
        """{ "header": "none" }"""),

        // ── blocks ────────────────────────────────────────────────────────────
        new Construct("paragraph", "block", "paragraph",
        [
            K("paragraph", ValueKind.Inlines, "The text: a string, or a list of inlines.", required: true),
            K("style", ValueKind.StyleId, "Paragraph style; the inherited one when left out."),
            K("spaceBefore", ValueKind.Length, "Space above, on top of the style."),
            K("spaceAfter", ValueKind.Length, "Space below, on top of the style."),
            K("keepWithNext", ValueKind.Boolean, "Keep on the page of the next paragraph."),
            K("keepLinesTogether", ValueKind.Boolean, "Keep the lines on one page."),
        ],
        "A paragraph. A plain string in a block list is a paragraph in the inherited style.",
        """{ "style": "Heading", "paragraph": "[[customer]]" }"""),

        new Construct("pageBreak", "block", "pageBreak",
        [K("pageBreak", ValueKind.True, "true.", required: true)],
        "The content after it starts on a new page.",
        """{ "pageBreak": true }"""),

        new Construct("spacer", "block", "spacer",
        [K("spacer", ValueKind.Length, "The height, at most 72pt.", required: true)],
        "Vertical space without a style.",
        """{ "spacer": "14pt" }"""),

        new Construct("if", "block", "if",
        [
            K("if", ValueKind.Condition, "The condition.", required: true),
            K("then", ValueKind.Blocks, "Blocks shown when it holds.", required: true),
            K("elseIf", ValueKind.Branches, "Further conditions, in order.", construct: "branch"),
            K("else", ValueKind.Blocks, "Blocks shown when none holds."),
        ],
        "Blocks shown only when a condition holds.",
        """{ "if": "order.status = \"paid\"", "then": [ "Paid." ], "elseIf": [ { "if": "order.status = \"overdue\"", "then": [ "Overdue." ] } ], "else": [ "Open." ] }"""),

        new Construct("branch", "block", null,
        [
            K("if", ValueKind.Condition, "The condition.", required: true),
            K("then", ValueKind.Blocks, "What is shown when it holds (blocks, rows, items or inlines, as the conditional it belongs to).", required: true),
        ],
        "One elseIf branch of any conditional.",
        """{ "if": "order.status = \"overdue\"", "then": [ "Overdue." ] }"""),

        new Construct("forEach", "block", "forEach",
        [
            K("forEach", ValueKind.Path, "The collection.", required: true),
            K("as", ValueKind.Name, "The item's name, used in paths inside: line.amount.", required: true),
            K("body", ValueKind.Blocks, "Blocks repeated for each item.", required: true),
        ],
        "Repeats blocks for every item. Inside, {{@index}}, {{@number}}, {{@first}}, {{@last}}, {{@count}} are the loop's metadata.",
        """{ "forEach": "order.lines", "as": "line", "body": [ "{{@number}}. {{line.description}}" ] }"""),

        new Construct("section", "block", "section",
        [
            K("section", ValueKind.Name, "The section's name (letters, digits, _ . -), unique in the definition.", required: true),
            K("blocks", ValueKind.Blocks, "Its blocks.", required: true),
        ],
        "A named group of blocks with no output of its own: the unit to find, read, replace or remove.",
        """{ "section": "items", "blocks": [ "Items" ] }"""),

        new Construct("component", "block", "component",
        [
            K("component", ValueKind.Name, "A component the host registered (see components).", required: true),
            K("params", ValueKind.Map, "Its parameters by name; left out for a component without parameters."),
        ],
        "A reusable part the host provides; its content is the host's current version.",
        """{ "component": "address", "params": { "address": "order.customer.address" } }"""),

        new Construct("list", "block", "list",
        [
            K("list", ValueKind.Items, "The items.", required: true),
            K("style", ValueKind.StyleId, "The list style.", required: true),
        ],
        "A bullet list.",
        """{ "style": "Bullets", "list": [ "First", { "level": 1, "item": "Nested" } ] }"""),

        new Construct("box", "block", "box",
        [
            K("box", ValueKind.Blocks, "The content.", required: true),
            K("style", ValueKind.StyleId, "The box style.", required: true),
        ],
        "A framed, shaded block.",
        """{ "style": "Panel", "box": [ "Paid – thank you!" ] }"""),

        new Construct("table", "block", "table",
        [
            K("table", ValueKind.Rows, "The rows: header rows first.", required: true),
            K("columns", ValueKind.Columns, "The columns: [\"10mm\", 4, 1] (fixed widths and relative weights).", required: true),
            K("style", ValueKind.StyleId, "The table style."),
            K("indent", ValueKind.Length, "Distance from the start of the frame; narrows the columns."),
            K("spaceBefore", ValueKind.Length, "Space before the table."),
            K("spaceAfter", ValueKind.Length, "Space after the table."),
        ],
        "A table.",
        """{ "style": "Grid", "columns": [ 3, 1 ], "table": [ { "header": true, "row": [ "Item", "Amount" ] }, { "forEachRow": "order.lines", "as": "line", "rows": [ { "row": [ "{{line.description}}", "{{line.amount:currency}}" ] } ] } ] }"""),

        new Construct("rule", "block", "rule",
        [K("rule", ValueKind.Object, "The rule.", required: true, construct: "ruleLine")],
        "A horizontal line.",
        """{ "rule": { "line": "0.5pt #D4D4D4", "spaceAbove": "4pt", "spaceBelow": "8pt" } }"""),

        new Construct("ruleLine", "block", null,
        [
            K("line", ValueKind.Line, "Thickness (at most 6pt) and colour.", required: true),
            K("spaceAbove", ValueKind.Length, "Space above."),
            K("spaceBelow", ValueKind.Length, "Space below."),
            K("width", ValueKind.Length, "A shorter rule: its width from the start."),
        ],
        "The value of rule.",
        """{ "line": "1.5pt #1A1A1A", "spaceBelow": "14pt", "width": "12mm" }"""),

        new Construct("toc", "block", "toc",
        [K("toc", ValueKind.Object, "The table of contents.", required: true, construct: "tocOptions")],
        "A table of contents over the headings (styles with an outline level); Word and index-refreshing converters build it.",
        """{ "toc": { "maxLevel": 2 } }"""),

        new Construct("tocOptions", "block", null,
        [
            K("maxLevel", ValueKind.Integer, "The deepest level listed, 1–9; 3 when left out."),
            K("levels", ValueKind.Map, "Entry styles by level: { \"1\": \"TocPart\" } (document-wide)."),
        ],
        "The value of toc.",
        """{ "maxLevel": 2, "levels": { "1": "TocPart" } }"""),

        new Construct("raw", "block", "raw",
        [K("raw", ValueKind.Object, "The XML.", required: true, construct: "rawXml")],
        "A block written as format XML, only when the host allows raw XML.",
        """{ "raw": { "docx": "<w:p xmlns:w=\"http://schemas.openxmlformats.org/wordprocessingml/2006/main\"><w:r><w:t>Raw</w:t></w:r></w:p>", "odt": "<text:p xmlns:text=\"urn:oasis:names:tc:opendocument:xmlns:text:1.0\">Raw</text:p>", "uses": [] } }"""),

        new Construct("rawXml", "block", null,
        [
            K("docx", ValueKind.Text, "The WordprocessingML paragraph or table.", required: true),
            K("odt", ValueKind.Text, "The ODF paragraph, heading, list or table.", required: true),
            K("uses", ValueKind.List, "The data paths the XML reads; none when left out."),
        ],
        "The value of raw.",
        """{ "docx": "<w:p xmlns:w=\"http://schemas.openxmlformats.org/wordprocessingml/2006/main\"/>", "odt": "<text:p xmlns:text=\"urn:oasis:names:tc:opendocument:xmlns:text:1.0\"/>", "uses": [] }"""),

        // ── list items ────────────────────────────────────────────────────────
        new Construct("item", "item", "item",
        [
            K("item", ValueKind.Inlines, "The text.", required: true),
            K("level", ValueKind.Integer, "The level, 0 when left out; a string item is level 0."),
        ],
        "A list item. A plain string is an item at level 0.",
        """{ "level": 1, "item": "{{check.note}}" }"""),

        new Construct("itemForEach", "item", "forEach",
        [
            K("forEach", ValueKind.Path, "The collection.", required: true),
            K("as", ValueKind.Name, "The item's name.", required: true),
            K("items", ValueKind.Items, "Items repeated for each.", required: true),
        ],
        "Repeats list items.",
        """{ "forEach": "order.checks", "as": "check", "items": [ "{{check.title}}" ] }"""),

        new Construct("itemIf", "item", "if",
        [
            K("if", ValueKind.Condition, "The condition.", required: true),
            K("then", ValueKind.Items, "Items shown when it holds.", required: true),
            K("elseIf", ValueKind.Branches, "Further conditions.", construct: "branch"),
            K("else", ValueKind.Items, "Items shown when none holds."),
        ],
        "List items shown only when a condition holds.",
        """{ "if": "check.note exists", "then": [ { "level": 1, "item": "{{check.note}}" } ] }"""),

        // ── rows and cells ────────────────────────────────────────────────────
        new Construct("row", "row", "row",
        [
            K("row", ValueKind.Cells, "The cells.", required: true),
            K("header", ValueKind.Boolean, "A header row, repeated on every page; header rows come first."),
            K("allowSplit", ValueKind.Boolean, "Let the row break across pages."),
            K("paragraphStyle", ValueKind.StyleId, "Paragraph style of this row's cells."),
        ],
        "A table row.",
        """{ "header": true, "row": [ "Item", "Amount" ] }"""),

        new Construct("forEachRow", "row", "forEachRow",
        [
            K("forEachRow", ValueKind.Path, "The collection.", required: true),
            K("as", ValueKind.Name, "The item's name.", required: true),
            K("rows", ValueKind.Rows, "Rows repeated for each item.", required: true),
        ],
        "Repeats rows.",
        """{ "forEachRow": "order.lines", "as": "line", "rows": [ { "row": [ "{{line.description}}", "{{line.amount:currency}}" ] } ] }"""),

        new Construct("rowsIf", "row", "rowsIf",
        [
            K("rowsIf", ValueKind.Condition, "The condition.", required: true),
            K("then", ValueKind.Rows, "Rows shown when it holds.", required: true),
            K("elseIf", ValueKind.Branches, "Further conditions.", construct: "branch"),
            K("else", ValueKind.Rows, "Rows shown when none holds."),
        ],
        "Rows shown only when a condition holds.",
        """{ "rowsIf": "order.discount > 0", "then": [ { "row": [ "Discount", "{{order.discount:currency}}" ] } ] }"""),

        new Construct("cell", "cell", "content",
        [
            K("content", ValueKind.BlocksOrText, "A string (one paragraph) or a list of blocks.", required: true),
            K("style", ValueKind.StyleId, "Paragraph style when content is one string."),
            K("span", ValueKind.Integer, "Columns spanned."),
            K("background", ValueKind.Color, "Background."),
            K("verticalAlign", ValueKind.Name, "top, center or bottom."),
            K("border", ValueKind.Edges, "The cell's own lines, all sides or per side."),
            K("padding", ValueKind.Padding, "The cell's own padding."),
        ],
        "A cell with options. A plain string is a cell with one paragraph.",
        """{ "span": 2, "background": "#F2F5F8", "content": [ "Total" ] }"""),

        // ── inlines ───────────────────────────────────────────────────────────
        new Construct("text", "inline", "text",
        [
            K("text", ValueKind.Template, "The text.", required: true),
            K("style", ValueKind.StyleId, "Character style."),
        ],
        "Styled text. A plain string in an inline list is unstyled text.",
        """{ "text": "{{order.number}}", "style": "Strong" }"""),

        new Construct("tabRight", "inline", "tabRight",
        [K("tabRight", ValueKind.True, "true.", required: true)],
        "A tab to a right-aligned stop at the end of the line.",
        """{ "tabRight": true }"""),

        new Construct("pageNumber", "inline", "pageNumber",
        [
            K("pageNumber", ValueKind.True, "true.", required: true),
            K("style", ValueKind.StyleId, "Character style."),
        ],
        "The page number.",
        """{ "pageNumber": true }"""),

        new Construct("pageCount", "inline", "pageCount",
        [
            K("pageCount", ValueKind.True, "true.", required: true),
            K("style", ValueKind.StyleId, "Character style."),
        ],
        "The number of pages.",
        """{ "pageCount": true }"""),

        new Construct("image", "inline", "image",
        [
            K("image", ValueKind.Name, "An entry of assets.", required: true),
            K("alt", ValueKind.Text, "Text describing the image.", required: true),
            K("width", ValueKind.Length, "Width; the height follows from the proportions when left out."),
            K("height", ValueKind.Length, "Height."),
        ],
        "An image.",
        """{ "image": "logo", "alt": "Logo", "height": "12mm" }"""),

        new Construct("expression", "inline", "expression",
        [
            K("expression", ValueKind.Condition, "{ \"raw\": …, \"uses\": … } only; other expressions are written in text as {{(condition):format}}.", required: true),
            K("format", ValueKind.Format, "The format, for example yesno.", required: true),
        ],
        "An expression over a raw condition.",
        """{ "expression": { "raw": "Count > 0", "uses": [ "Count" ] }, "format": "yesno" }"""),

        new Construct("inlineIf", "inline", "if",
        [
            K("if", ValueKind.Condition, "The condition.", required: true),
            K("then", ValueKind.TextInlines, "Text shown when it holds.", required: true),
            K("elseIf", ValueKind.Branches, "Further conditions.", construct: "branch"),
            K("else", ValueKind.TextInlines, "Text shown when none holds."),
        ],
        "Text inside a paragraph shown only when a condition holds (text, styled text and nested ifs only).",
        """{ "if": "line.inStock", "then": [ " (in stock)" ], "else": [ { "text": " (back-ordered)", "style": "Strong" } ] }"""),

        new Construct("rawCondition", "value", null,
        [
            K("raw", ValueKind.Text, "The condition text, any Templify condition.", required: true),
            K("uses", ValueKind.List, "The data paths it reads; none when left out."),
        ],
        "A condition written as Templify text where the string form cannot say it.",
        """{ "raw": "Count > 0 and IsActive", "uses": [ "Count", "IsActive" ] }"""),
    ];

    /// <summary>The value forms, for the description.</summary>
    public static IReadOnlyList<(string Name, string Description)> Values { get; } =
    [
        ("text", "Literal text with {{path}} (a value), {{path:format}}, {{(condition):format}} (an expression) and [[key]] (a translatable text). \\t is a tab, \\n a line break. Markdown in values (**bold**) is rendered."),
        ("path", "A data path with dots: order.customer.name; an index: order.lines[0].amount; inside a loop the item's name: line.amount; loop metadata: @index, @number, @first, @last, @count."),
        ("condition", "Templify's syntax: a path alone (truthy), comparisons = != > >= < <= with a quoted string or a number (order.status = \"paid\", order.total > 1000) or another path (entry.ownerId = owner.id; a top-level path is written [limit]); in (\"a\", \"b\"); contains, startswith, endswith; exists, is empty, is not empty; and, or, not, parentheses."),
        ("format", "date:yyyy-MM-dd, number:N2, currency, uppercase, lowercase, raw, join (join:\", \", join:name:\"; \"), yesno, checkbox, checkmark, truefalse, onoff, enabled, active, and host formats."),
        ("length", "A number with pt, mm, cm or in: \"6pt\", \"10mm\"."),
        ("color", "\"#1F4E79\" or a theme token \"$accent\"."),
        ("line", "Thickness and colour: \"0.5pt #D4D4D4\", \"1pt $accent\"."),
        ("padding", "One to four lengths in CSS order (top, right, bottom, left): \"6pt\", \"6pt 8pt\", \"8pt 6pt 9pt\", \"8pt 6pt 9pt 6pt\"."),
    ];
}
