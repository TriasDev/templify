// Copyright (c) 2026 TriasDev GmbH & Co. KG
// Licensed under the MIT License. See LICENSE file in the project root for full license information.

using TriasDev.Templify.Builder.Model;

namespace TriasDev.Templify.Builder;

/// <summary>Vertical alignment of a table cell's content.</summary>
public enum CellVerticalAlignment
{
    /// <summary>At the top.</summary>
    Top = 0,

    /// <summary>Centered.</summary>
    Center = 1,

    /// <summary>At the bottom.</summary>
    Bottom = 2,
}

/// <summary>
/// Names a table style: borders, rules, padding and header shading. Table styles are a builder concept: Word table
/// styles have no ODF counterpart, so each writer turns the style into the format's own formatting.
/// </summary>
public sealed record TableStyleKey
{
    /// <summary>Initializes a table style key.</summary>
    /// <param name="id">Letters, digits, <c>_</c> and <c>-</c>, starting with a letter or <c>_</c>.</param>
    public TableStyleKey(string id)
    {
        Id = StyleKeyRules.ValidateId(id, nameof(id));
    }

    /// <summary>Gets the id.</summary>
    public string Id { get; }
}

/// <summary>Sets a table style's borders, rules, padding and header shading. Unset parts are absent.</summary>
public sealed class TableStyleComposer
{
    private readonly StyleSheetComposer _owner;
    private readonly TableStyleDefinition _style;

    internal TableStyleComposer(StyleSheetComposer owner, TableStyleDefinition style)
    {
        _owner = owner;
        _style = style;
    }

    /// <summary>Sets the paragraph style of body-row paragraphs that have no style of their own.</summary>
    /// <param name="style">The paragraph style; the style sheet must define it.</param>
    /// <returns>This composer.</returns>
    public TableStyleComposer ParagraphStyle(ParagraphStyleKey style)
    {
        _owner.EnsureOpen();
        _style.ParagraphStyle = style ?? throw new ArgumentNullException(nameof(style));
        return this;
    }

    /// <summary>Sets the paragraph style of header-row paragraphs that have no style of their own.</summary>
    /// <param name="style">The paragraph style; the style sheet must define it.</param>
    /// <returns>This composer.</returns>
    public TableStyleComposer HeaderParagraphStyle(ParagraphStyleKey style)
    {
        _owner.EnsureOpen();
        _style.HeaderParagraphStyle = style ?? throw new ArgumentNullException(nameof(style));
        return this;
    }

    /// <summary>Sets the border around the table.</summary>
    /// <param name="width">The line width.</param>
    /// <param name="color">The colour.</param>
    /// <returns>This composer.</returns>
    public TableStyleComposer OuterBorder(Length width, Color color) => OuterBorder(Sides.All, width, color);

    /// <summary>Sets the border on some sides of the table, for example only a rule above it.</summary>
    /// <param name="sides">The sides; not <see cref="Sides.None"/>.</param>
    /// <param name="width">The line width.</param>
    /// <param name="color">The colour.</param>
    /// <returns>This composer.</returns>
    public TableStyleComposer OuterBorder(Sides sides, Length width, Color color)
    {
        _owner.EnsureOpen();
        _style.Outer = _style.Outer.With(StyleRanges.Sides(sides, nameof(sides)), Line(width, color));
        return this;
    }

    /// <summary>Sets the rules between rows.</summary>
    /// <param name="width">The line width.</param>
    /// <param name="color">The colour.</param>
    /// <returns>This composer.</returns>
    public TableStyleComposer RowRule(Length width, Color color)
    {
        _owner.EnsureOpen();
        _style.RowRule = Line(width, color);
        return this;
    }

    /// <summary>Sets the rules between columns.</summary>
    /// <param name="width">The line width.</param>
    /// <param name="color">The colour.</param>
    /// <returns>This composer.</returns>
    public TableStyleComposer ColumnRule(Length width, Color color)
    {
        _owner.EnsureOpen();
        _style.ColumnRule = Line(width, color);
        return this;
    }

    /// <summary>Sets the rule under the header rows.</summary>
    /// <param name="width">The line width.</param>
    /// <param name="color">The colour.</param>
    /// <returns>This composer.</returns>
    public TableStyleComposer HeaderRule(Length width, Color color)
    {
        _owner.EnsureOpen();
        _style.HeaderRule = Line(width, color);
        return this;
    }

    /// <summary>Sets the background of the header rows.</summary>
    /// <param name="color">The colour.</param>
    /// <returns>This composer.</returns>
    public TableStyleComposer HeaderBackground(Color color)
    {
        _owner.EnsureOpen();
        _style.HeaderBackground = color;
        return this;
    }

    /// <summary>Sets the space between a cell's edges and its content.</summary>
    /// <param name="vertical">Top and bottom.</param>
    /// <param name="horizontal">Left and right.</param>
    /// <returns>This composer.</returns>
    public TableStyleComposer CellPadding(Length vertical, Length horizontal) => CellPadding(vertical, horizontal, vertical, horizontal);

    /// <summary>Sets the space between a cell's edges and its content, per side.</summary>
    /// <param name="top">The top padding.</param>
    /// <param name="right">The right padding.</param>
    /// <param name="bottom">The bottom padding.</param>
    /// <param name="left">The left padding.</param>
    /// <returns>This composer.</returns>
    public TableStyleComposer CellPadding(Length top, Length right, Length bottom, Length left)
    {
        _owner.EnsureOpen();
        _style.Padding = StyleRanges.Insets(top, right, bottom, left);
        return this;
    }

    private static BorderLine Line(Length width, Color color)
    {
        if (width <= Length.Zero || width > 6.Pt())
        {
            throw new ArgumentOutOfRangeException(nameof(width), width, "A line is more than 0 and at most 6 pt wide.");
        }

        return new BorderLine(width, color);
    }
}

/// <summary>Defines a table's columns. Valid only inside the lambda it is passed to.</summary>
public sealed class ColumnsComposer
{
    private readonly List<ColumnSpec> _columns;

    internal ColumnsComposer(List<ColumnSpec> columns)
    {
        _columns = columns;
    }

    /// <summary>Adds a column of a fixed width.</summary>
    /// <param name="width">The width; greater than zero.</param>
    /// <returns>This composer.</returns>
    public ColumnsComposer Fixed(Length width)
    {
        _columns.Add(new ColumnSpec(StyleRanges.Positive(width, nameof(width)), 0));
        return this;
    }

    /// <summary>Adds a column that takes a share of the width the fixed columns leave: <c>Relative(2)</c> is twice <c>Relative(1)</c>.</summary>
    /// <param name="weight">The share; greater than zero.</param>
    /// <returns>This composer.</returns>
    public ColumnsComposer Relative(double weight)
    {
        if (double.IsNaN(weight) || weight <= 0 || weight > 1000)
        {
            throw new ArgumentOutOfRangeException(nameof(weight), weight, "A relative column weight is greater than 0 and at most 1000.");
        }

        _columns.Add(new ColumnSpec(null, weight));
        return this;
    }
}

/// <summary>
/// Describes a table: columns, header rows and rows. Valid only inside the lambda passed to
/// <see cref="BlockComposer.Table"/>. Tables always have a fixed layout: the widths are the definition's, not the content's.
/// </summary>
public sealed class TableComposer
{
    private readonly BuildContext _context;
    private readonly LoopScope? _scope;
    private readonly TableBlock _table;
    private bool _isOpen = true;

    internal TableComposer(BuildContext context, LoopScope? scope, TableBlock table)
    {
        _context = context;
        _scope = scope;
        _table = table;
    }

    /// <summary>Applies a table style.</summary>
    /// <param name="style">The style; the style sheet must define it.</param>
    /// <returns>This composer.</returns>
    public TableComposer Style(TableStyleKey style)
    {
        EnsureOpen();
        _table.Style = style ?? throw new ArgumentNullException(nameof(style));
        return this;
    }

    /// <summary>Defines the columns. Relative columns share what fixed columns leave of the container's width.</summary>
    /// <param name="columns">Adds the columns.</param>
    /// <returns>This composer.</returns>
    public TableComposer Columns(Action<ColumnsComposer> columns)
    {
        ArgumentNullException.ThrowIfNull(columns);
        EnsureOpen();
        _table.Columns.Clear();
        columns(new ColumnsComposer(_table.Columns));
        return this;
    }

    /// <summary>Sets the space after the table.</summary>
    /// <param name="space">The space; not negative.</param>
    /// <returns>This composer.</returns>
    public TableComposer SpaceAfter(Length space)
    {
        EnsureOpen();
        _table.SpaceAfter = StyleRanges.NotNegative(space, nameof(space));
        return this;
    }

    /// <summary>Sets the space before the table.</summary>
    /// <param name="space">The space; not negative.</param>
    /// <returns>This composer.</returns>
    public TableComposer SpaceBefore(Length space)
    {
        EnsureOpen();
        _table.SpaceBefore = StyleRanges.NotNegative(space, nameof(space));
        return this;
    }

    /// <summary>Steps the table in from the start of its frame; the columns share the rest.</summary>
    /// <param name="indent">The distance; not negative and less than the frame (checked when building).</param>
    /// <returns>This composer.</returns>
    public TableComposer Indent(Length indent)
    {
        EnsureOpen();
        // No indent is the table at the frame's start: zero writes nothing, so both formats place it alike.
        _table.Indent = StyleRanges.NotNegative(indent, nameof(indent)) == Length.Zero ? null : indent;
        return this;
    }

    /// <summary>Adds a header row, repeated at the top of every page. Header rows come before all other rows.</summary>
    /// <param name="row">Describes the row's cells.</param>
    /// <returns>This composer.</returns>
    public TableComposer HeaderRow(Action<RowComposer> row)
    {
        ArgumentNullException.ThrowIfNull(row);
        EnsureOpen();
        if (_table.Rows.Count > _table.Rows.OfType<TableRowModel>().Count(r => r.IsHeader))
        {
            throw new InvalidOperationException("Header rows come before all other rows of a table.");
        }

        _table.Rows.Add(ComposeRow(row, isHeader: true));
        return this;
    }

    /// <summary>Adds a row.</summary>
    /// <param name="row">Describes the row's cells.</param>
    /// <returns>This composer.</returns>
    public TableComposer Row(Action<RowComposer> row)
    {
        ArgumentNullException.ThrowIfNull(row);
        EnsureOpen();
        _table.Rows.Add(ComposeRow(row, isHeader: false));
        return this;
    }

    /// <summary>Repeats rows for every item of a typed collection.</summary>
    /// <typeparam name="T">The item type.</typeparam>
    /// <param name="collection">The collection, from <see cref="TemplatePath{T}.Items{TItem}"/>.</param>
    /// <param name="itemName">The iteration variable.</param>
    /// <param name="rows">Describes the rows for each item; it receives the typed item.</param>
    /// <returns>This composer.</returns>
    public TableComposer ForEachRow<T>(TemplateCollection<T> collection, string itemName, Action<LoopItem<T>, RowsComposer> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ForEachRow(collection.Untyped, itemName, (item, r) => rows(new LoopItem<T>(item, collection.Naming), r));
        return this;
    }

    /// <summary>
    /// Repeats rows for every item of a collection: <c>{{#foreach item in collection}}</c> and <c>{{/foreach}}</c> in marker
    /// rows of their own, which Templify removes when it fills the table.
    /// </summary>
    /// <param name="collection">The data path of the collection.</param>
    /// <param name="itemName">The iteration variable (rules as for <see cref="BlockComposer.ForEach"/>).</param>
    /// <param name="rows">Describes the rows repeated for each item; it receives the item.</param>
    /// <returns>This composer.</returns>
    public TableComposer ForEachRow(TemplatePath collection, string itemName, Action<LoopItem, RowsComposer> rows)
    {
        EnsureOpen();
        _table.Rows.Add(RowsComposer.ComposeLoop(_context, _scope, collection, itemName, rows));
        return this;
    }

    /// <summary>Adds rows shown only when a condition holds: <c>{{#if …}}</c> … <c>{{/if}}</c> in marker rows.</summary>
    /// <param name="condition">The condition.</param>
    /// <param name="rows">Describes the rows.</param>
    /// <returns>The chain, to add elseif and else rows.</returns>
    public RowsIfChain RowsIf(Condition condition, Action<RowsComposer> rows)
    {
        EnsureOpen();
        return RowsComposer.ComposeConditional(_context, _scope, _table.Rows, condition, rows, () => _isOpen);
    }

    internal void Close() => _isOpen = false;

    private TableRowModel ComposeRow(Action<RowComposer> row, bool isHeader) => RowsComposer.ComposeRow(_context, _scope, row, isHeader);

    private void EnsureOpen()
    {
        if (!_isOpen)
        {
            throw new InvalidOperationException("A table composer was used outside the lambda it was passed to.");
        }
    }
}

/// <summary>
/// Describes body rows inside a row loop or a row conditional: rows, nested row conditionals and loops. Valid only
/// inside the lambda it is passed to.
/// </summary>
public sealed class RowsComposer
{
    private readonly BuildContext _context;
    private readonly LoopScope? _scope;
    private readonly List<TableRowItem> _rows;
    private bool _isOpen = true;

    internal RowsComposer(BuildContext context, LoopScope? scope, List<TableRowItem> rows)
    {
        _context = context;
        _scope = scope;
        _rows = rows;
    }

    /// <summary>Adds a row.</summary>
    /// <param name="row">Describes the row's cells.</param>
    /// <returns>This composer.</returns>
    public RowsComposer Row(Action<RowComposer> row)
    {
        ArgumentNullException.ThrowIfNull(row);
        EnsureOpen();
        _rows.Add(ComposeRow(_context, _scope, row, isHeader: false));
        return this;
    }

    /// <summary>Repeats rows for every item of a typed collection.</summary>
    /// <typeparam name="T">The item type.</typeparam>
    /// <param name="collection">The collection, from <see cref="TemplatePath{T}.Items{TItem}"/>.</param>
    /// <param name="itemName">The iteration variable.</param>
    /// <param name="rows">Describes the rows for each item; it receives the typed item.</param>
    /// <returns>This composer.</returns>
    public RowsComposer ForEachRow<T>(TemplateCollection<T> collection, string itemName, Action<LoopItem<T>, RowsComposer> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ForEachRow(collection.Untyped, itemName, (item, r) => rows(new LoopItem<T>(item, collection.Naming), r));
        return this;
    }

    /// <summary>Repeats rows for every item of a collection, in marker rows of their own.</summary>
    /// <param name="collection">The data path of the collection.</param>
    /// <param name="itemName">The iteration variable.</param>
    /// <param name="rows">Describes the rows repeated for each item.</param>
    /// <returns>This composer.</returns>
    public RowsComposer ForEachRow(TemplatePath collection, string itemName, Action<LoopItem, RowsComposer> rows)
    {
        EnsureOpen();
        _rows.Add(ComposeLoop(_context, _scope, collection, itemName, rows));
        return this;
    }

    /// <summary>Adds rows shown only when a condition holds, in marker rows of their own.</summary>
    /// <param name="condition">The condition.</param>
    /// <param name="rows">Describes the rows.</param>
    /// <returns>The chain, to add elseif and else rows.</returns>
    public RowsIfChain RowsIf(Condition condition, Action<RowsComposer> rows)
    {
        EnsureOpen();
        return ComposeConditional(_context, _scope, _rows, condition, rows, () => _isOpen);
    }

    internal void Close() => _isOpen = false;

    internal static TableRowModel ComposeRow(BuildContext context, LoopScope? scope, Action<RowComposer> row, bool isHeader)
    {
        TableRowModel model = new TableRowModel(isHeader);
        RowComposer composer = new RowComposer(context, scope, model);
        row(composer);
        composer.Close();
        return model;
    }

    internal static List<TableRowItem> Compose(BuildContext context, LoopScope? scope, Action<RowsComposer> rows)
    {
        List<TableRowItem> items = new List<TableRowItem>();
        RowsComposer composer = new RowsComposer(context, scope, items);
        rows(composer);
        composer.Close();
        return items;
    }

    internal static TableRowLoop ComposeLoop(BuildContext context, LoopScope? scope, TemplatePath collection, string itemName, Action<LoopItem, RowsComposer> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        if (collection.IsRoot || collection.IsMetadata)
        {
            throw new ArgumentException("A row loop needs a collection path from the data or from a loop item.", nameof(collection));
        }

        LoopScope.CheckUse(context, scope, collection);
        LoopScope loopScope = new LoopScope(LoopScope.ValidateItemName(itemName, scope), LoopScope.ValidateCollection(collection, itemName), scope);
        TableRowLoop loop = new TableRowLoop(collection, itemName);
        RowsComposer composer = new RowsComposer(context, loopScope, loop.Rows);
        rows(new LoopItem(loopScope), composer);
        composer.Close();
        return loop;
    }

    internal static RowsIfChain ComposeConditional(BuildContext context, LoopScope? scope, List<TableRowItem> target, Condition condition, Action<RowsComposer> rows, Func<bool> isOpen)
    {
        ArgumentNullException.ThrowIfNull(condition);
        ArgumentNullException.ThrowIfNull(rows);
        BlockComposer.CheckCondition(context, scope, condition);
        TableRowConditional conditional = new TableRowConditional();
        conditional.Branches.Add((condition, Compose(context, scope, rows)));
        target.Add(conditional);
        return new RowsIfChain(context, scope, conditional, isOpen);
    }

    private void EnsureOpen()
    {
        if (!_isOpen)
        {
            throw new InvalidOperationException("A rows composer was used outside the lambda it was passed to.");
        }
    }
}

/// <summary>Continues conditional rows: <see cref="ElseIf"/> and a last <see cref="Else"/>.</summary>
public sealed class RowsIfChain
{
    private readonly BuildContext _context;
    private readonly LoopScope? _scope;
    private readonly TableRowConditional _conditional;
    private readonly Func<bool> _isOpen;

    internal RowsIfChain(BuildContext context, LoopScope? scope, TableRowConditional conditional, Func<bool> isOpen)
    {
        _context = context;
        _scope = scope;
        _conditional = conditional;
        _isOpen = isOpen;
    }

    /// <summary>Adds rows for a further condition: <c>{{#elseif …}}</c>.</summary>
    /// <param name="condition">The condition.</param>
    /// <param name="rows">Describes the rows.</param>
    /// <returns>This chain.</returns>
    public RowsIfChain ElseIf(Condition condition, Action<RowsComposer> rows)
    {
        ArgumentNullException.ThrowIfNull(condition);
        ArgumentNullException.ThrowIfNull(rows);
        EnsureOpen();
        BlockComposer.CheckCondition(_context, _scope, condition);
        _conditional.Branches.Add((condition, RowsComposer.Compose(_context, _scope, rows)));
        return this;
    }

    /// <summary>Adds the rows shown when no condition holds: <c>{{#else}}</c>. It ends the chain.</summary>
    /// <param name="rows">Describes the rows.</param>
    public void Else(Action<RowsComposer> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        EnsureOpen();
        _conditional.Else = RowsComposer.Compose(_context, _scope, rows);
    }

    private void EnsureOpen()
    {
        if (_conditional.Else != null)
        {
            throw new InvalidOperationException("The conditional rows already have an else part; nothing can follow it.");
        }

        if (!_isOpen())
        {
            throw new InvalidOperationException("Conditional rows were continued outside the lambda they were started in.");
        }
    }
}

/// <summary>Describes the cells of a row. Valid only inside the lambda it is passed to.</summary>
public sealed class RowComposer
{
    private readonly BuildContext _context;
    private readonly LoopScope? _scope;
    private readonly TableRowModel _row;
    private bool _isOpen = true;

    internal RowComposer(BuildContext context, LoopScope? scope, TableRowModel row)
    {
        _context = context;
        _scope = scope;
        _row = row;
    }

    /// <summary>Adds a cell with literal text in the inherited paragraph style (row, table style, style sheet default).</summary>
    /// <param name="text">The text.</param>
    /// <returns>This composer.</returns>
    public RowComposer Cell(string text) => Cell(c => c.Paragraph(text));

    /// <summary>Adds a cell with literal text.</summary>
    /// <param name="style">The paragraph style.</param>
    /// <param name="text">The text.</param>
    /// <returns>This composer.</returns>
    public RowComposer Cell(ParagraphStyleKey style, string text) => Cell(c => c.Paragraph(style, text));

    /// <summary>Adds a cell holding one value from the data.</summary>
    /// <param name="value">The data path.</param>
    /// <returns>This composer.</returns>
    public RowComposer Cell(TemplatePath value) => Cell(c => c.Paragraph(value));

    /// <summary>Adds a cell holding one value from the data.</summary>
    /// <param name="style">The paragraph style.</param>
    /// <param name="value">The data path.</param>
    /// <returns>This composer.</returns>
    public RowComposer Cell(ParagraphStyleKey style, TemplatePath value) => Cell(c => c.Paragraph(style, value));

    /// <summary>Adds a cell with any block content and the cell's own options (span, background, alignment).</summary>
    /// <param name="cell">Describes the cell.</param>
    /// <returns>This composer.</returns>
    public RowComposer Cell(Action<CellComposer> cell)
    {
        ArgumentNullException.ThrowIfNull(cell);
        EnsureOpen();
        TableCellModel model = new TableCellModel();
        CellComposer composer = new CellComposer(_context, model, _scope);
        cell(composer);
        composer.Close();
        _row.Cells.Add(model);
        return this;
    }

    /// <summary>
    /// Sets the paragraph style of this row's paragraphs that have no style of their own, instead of the table
    /// style's text style (for example a totals row).
    /// </summary>
    /// <param name="style">The paragraph style.</param>
    /// <returns>This composer.</returns>
    public RowComposer ParagraphStyle(ParagraphStyleKey style)
    {
        ArgumentNullException.ThrowIfNull(style);
        EnsureOpen();
        _row.ParagraphStyle = style;
        return this;
    }

    /// <summary>Lets the row break across pages; by default a row is kept on one page.</summary>
    /// <returns>This composer.</returns>
    public RowComposer AllowSplit()
    {
        EnsureOpen();
        _row.AllowSplit = true;
        return this;
    }

    internal void Close() => _isOpen = false;

    private void EnsureOpen()
    {
        if (!_isOpen)
        {
            throw new InvalidOperationException("A row composer was used outside the lambda it was passed to.");
        }
    }
}

/// <summary>
/// Describes a table cell: any block content (paragraphs, conditions, loops, nested tables) plus the cell's options.
/// Valid only inside the lambda it is passed to.
/// </summary>
public sealed class CellComposer : BlockComposer
{
    private readonly TableCellModel _cell;

    internal CellComposer(BuildContext context, TableCellModel cell, LoopScope? scope)
        : base(context, cell.Content, scope)
    {
        _cell = cell;
    }

    /// <summary>Lets the cell span several columns.</summary>
    /// <param name="columns">The number of columns; at least 1.</param>
    /// <returns>This composer.</returns>
    public CellComposer ColumnSpan(int columns)
    {
        if (columns < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(columns), columns, "A cell spans at least one column.");
        }

        _cell.Span = columns;
        return this;
    }

    /// <summary>
    /// Draws a line of the cell's own on some sides, replacing the table style's line there. On an edge shared with a
    /// neighbour both formats draw the wider line. Repeated calls add sides; the last line for a side wins.
    /// </summary>
    /// <param name="sides">The sides; not <see cref="Sides.None"/>.</param>
    /// <param name="width">The line width; more than 0 and at most 6 pt.</param>
    /// <param name="color">The colour.</param>
    /// <returns>This composer.</returns>
    public CellComposer Border(Sides sides, Length width, Color color)
    {
        _cell.Borders = (_cell.Borders ?? Edges.None).With(StyleRanges.Sides(sides, nameof(sides)), StyleRanges.Line(width, color, nameof(width)));
        return this;
    }

    /// <summary>Sets the cell's own padding, replacing the table style's for this cell.</summary>
    /// <param name="top">The top padding.</param>
    /// <param name="right">The right padding.</param>
    /// <param name="bottom">The bottom padding.</param>
    /// <param name="left">The left padding.</param>
    /// <returns>This composer.</returns>
    public CellComposer Padding(Length top, Length right, Length bottom, Length left)
    {
        _cell.Padding = StyleRanges.Insets(top, right, bottom, left);
        return this;
    }

    /// <summary>Sets the cell's background.</summary>
    /// <param name="color">The colour.</param>
    /// <returns>This composer.</returns>
    public CellComposer Background(Color color)
    {
        _cell.Background = color;
        return this;
    }

    /// <summary>Sets the vertical alignment of the cell's content.</summary>
    /// <param name="alignment">The alignment.</param>
    /// <returns>This composer.</returns>
    public CellComposer VerticalAlignment(CellVerticalAlignment alignment)
    {
        if (!Enum.IsDefined(alignment))
        {
            throw new ArgumentOutOfRangeException(nameof(alignment), alignment, "Unknown alignment.");
        }

        _cell.VerticalAlignment = alignment;
        return this;
    }
}

/// <summary>Resolves column widths against the frame a table sits in, and checks that they fit.</summary>
internal static class TableLayout
{
    /// <summary>The widths of the columns: fixed ones as given, relative ones sharing the rest.</summary>
    public static Length[] Resolve(IReadOnlyList<ColumnSpec> columns, Length frame)
    {
        Length fixedSum = columns.Where(c => c.Fixed is not null).Aggregate(Length.Zero, (sum, c) => sum + c.Fixed!.Value);
        Length rest = frame - fixedSum;
        double weights = columns.Where(c => c.Fixed is null).Sum(c => c.Weight);
        Length[] widths = new Length[columns.Count];
        Length assigned = Length.Zero;
        int lastRelative = columns.ToList().FindLastIndex(c => c.Fixed is null);
        for (int i = 0; i < columns.Count; i++)
        {
            if (columns[i].Fixed is { } fixedWidth)
            {
                widths[i] = fixedWidth;
            }
            else if (i == lastRelative)
            {
                widths[i] = rest - assigned;
            }
            else
            {
                widths[i] = Length.FromPoints(rest.Points * columns[i].Weight / weights);
                assigned += widths[i];
            }
        }

        return widths;
    }

    /// <summary>The width a cell's content has: its columns minus its left and right padding.</summary>
    public static Length CellFrame(Length[] widths, int firstColumn, int span, Insets padding)
    {
        Length width = Length.Zero;
        for (int i = firstColumn; i < Math.Min(firstColumn + span, widths.Length); i++)
        {
            width += widths[i];
        }

        return width - padding.Left - padding.Right;
    }

    /// <summary>The padding of a cell: its own, else its table style's, else Word's default.</summary>
    public static Insets PaddingOf(TableCellModel cell, TableStyleDefinition? style) => cell.Padding ?? style?.Padding ?? TableStyleDefinition.DefaultPadding;

    /// <summary>Reports tables whose columns do not fit, whose rows have the wrong number of cells, or whose style is undefined.</summary>
    public static void Check(IEnumerable<Block> blocks, Length frame, StyleSheet styles, BuildContext context)
    {
        CheckRules(blocks, frame, context);
        foreach (TableBlock table in BlockTree.Tables(blocks))
        {
            CheckTable(table, frame, styles, context);
        }
    }

    /// <summary>Reports rules of a container that are wider than its frame.</summary>
    private static void CheckRules(IEnumerable<Block> blocks, Length frame, BuildContext context)
    {
        foreach (RuleBlock rule in BlockTree.InContainer(blocks).OfType<RuleBlock>().Where(r => r.Width > frame))
        {
            context.At(rule);
            context.Error(DiagnosticCodes.TableTooWide, $"A rule is {rule.Width} wide, but its container is {frame} wide.");
        }
    }

    private static void CheckTable(TableBlock table, Length frame, StyleSheet styles, BuildContext context)
    {
        context.At(table);
        if (table.Columns.Count == 0)
        {
            context.Error(DiagnosticCodes.TableWithoutColumns, "A table has no columns; define them with Columns(...).");
            return;
        }

        if (table.Style is { } style && styles.Find(style) == null)
        {
            context.Error(DiagnosticCodes.UndefinedStyle, $"A table uses the table style '{style.Id}', which the template's style sheet does not define.");
        }

        if (table.BoxStyle is { } box && styles.Find(box) == null)
        {
            context.Error(DiagnosticCodes.UndefinedStyle, $"A box uses the box style '{box.Id}', which the template's style sheet does not define.");
        }

        // Compared in twips, the unit written: 160 mm and an A4 frame (210 − 25 − 25 mm) differ by a rounding millipoint.
        if (table.Indent is { } indent && indent.Twips >= frame.Twips)
        {
            context.Error(DiagnosticCodes.TableTooWide, $"A table is indented by {indent}, but its container is only {frame} wide.");
            return;
        }

        frame = table.ColumnFrame(frame);
        Length fixedSum = table.Columns.Where(c => c.Fixed is not null).Aggregate(Length.Zero, (sum, c) => sum + c.Fixed!.Value);
        bool hasRelative = table.Columns.Any(c => c.Fixed is null);
        if (fixedSum > frame || (hasRelative && fixedSum == frame))
        {
            context.Error(
                DiagnosticCodes.TableTooWide,
                $"A table's fixed columns take {fixedSum} of the {frame} available{(hasRelative ? ", leaving nothing for its relative columns" : string.Empty)}.");
            return;
        }

        Length[] widths = Resolve(table.Columns, frame);
        TableStyleDefinition? tableStyle = styles.Resolve(table);
        foreach (TableRowModel row in table.AllRows())
        {
            int cells = row.Cells.Sum(c => c.Span);
            if (cells != table.Columns.Count)
            {
                context.Error(
                    DiagnosticCodes.RowCellCount,
                    $"A table row spans {cells} column(s), but the table has {table.Columns.Count}.");
                continue;
            }

            int column = 0;
            foreach (TableCellModel cell in row.Cells)
            {
                // Only padding the definition sets is an error when it takes the whole width: a narrow gutter column
                // with Word's default cell margins built before #296 and still does.
                Insets padding = PaddingOf(cell, tableStyle);
                Length cellFrame = CellFrame(widths, column, cell.Span, padding);
                bool ownPadding = cell.Padding != null || (tableStyle != null && tableStyle.Padding != TableStyleDefinition.DefaultPadding);
                if (cellFrame <= Length.Zero && ownPadding)
                {
                    context.At(table);
                    context.Error(DiagnosticCodes.TableTooWide, $"A cell's left and right padding ({padding.Left}, {padding.Right}) take all of its {cellFrame + padding.Left + padding.Right} width.");
                }
                else
                {
                    Check(cell.Content, cellFrame, styles, context);
                }

                column += cell.Span;
            }
        }
    }
}
