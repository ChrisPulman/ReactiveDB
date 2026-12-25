// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;
using ReactiveDB.UI.Data.Results;
using ReactiveUI.Primitives;
using ReactiveUI.Primitives.Signals;

namespace ReactiveDB.UI.Views;

/// <summary>Draws only the visible cells of a row source, so its cost does not depend on the number of rows or columns.</summary>
/// <remarks>Members take columns of the result. Only <see cref="GridRange"/> counts the positions of visible columns.</remarks>
internal sealed partial class ResultGrid : Control, IDisposable
{
    /// <summary>Answer to a key that needs a selected row.</summary>
    internal const string NothingSelected = "Select a row first.";

    /// <summary>Text size before the user changes it.</summary>
    internal const double DefaultTextSize = 12.5;

    /// <summary>Row height relative to the text size.</summary>
    private const double RowShare = 1.92;

    /// <summary>Header height relative to the text size.</summary>
    private const double HeaderShare = 2.24;

    /// <summary>Widest automatic column.</summary>
    private const double MaximumWidth = 340;

    /// <summary>Widest column fitted on request.</summary>
    private const double MaximumFit = 1600;

    /// <summary>Rows considered for an automatic width.</summary>
    private const int MeasuredRows = 40;

    /// <summary>Longest texts measured for a width. The others are shorter and hardly ever wider.</summary>
    private const int MeasuredTexts = 3;

    /// <summary>Approximate digit width relative to the text size.</summary>
    private const double DigitWidth = 0.65;

    /// <summary>Digits reserved for row numbers.</summary>
    private const int MinimumDigits = 2;

    /// <summary>Identifies the background.</summary>
    private static readonly StyledProperty<IBrush?> SurfaceProperty = AvaloniaProperty.Register<ResultGrid, IBrush?>(nameof(Surface));

    /// <summary>Identifies the alternating row background.</summary>
    private static readonly StyledProperty<IBrush?> StripeProperty = AvaloniaProperty.Register<ResultGrid, IBrush?>(nameof(Stripe));

    /// <summary>Identifies the header background.</summary>
    private static readonly StyledProperty<IBrush?> HeaderProperty = AvaloniaProperty.Register<ResultGrid, IBrush?>(nameof(Header));

    /// <summary>Identifies the divider brush.</summary>
    private static readonly StyledProperty<IBrush?> LineProperty = AvaloniaProperty.Register<ResultGrid, IBrush?>(nameof(Line));

    /// <summary>Identifies the text brush.</summary>
    private static readonly StyledProperty<IBrush?> TextProperty = AvaloniaProperty.Register<ResultGrid, IBrush?>(nameof(Text));

    /// <summary>Identifies the secondary text brush.</summary>
    private static readonly StyledProperty<IBrush?> MutedProperty = AvaloniaProperty.Register<ResultGrid, IBrush?>(nameof(Muted));

    /// <summary>Identifies the focus brush.</summary>
    private static readonly StyledProperty<IBrush?> AccentProperty = AvaloniaProperty.Register<ResultGrid, IBrush?>(nameof(Accent));

    /// <summary>Identifies the selection brush.</summary>
    private static readonly StyledProperty<IBrush?> SelectionProperty = AvaloniaProperty.Register<ResultGrid, IBrush?>(nameof(Selection));

    /// <summary>Identifies the brush of changed values.</summary>
    private static readonly StyledProperty<IBrush?> ChangedProperty = AvaloniaProperty.Register<ResultGrid, IBrush?>(nameof(Changed));

    /// <summary>Identifies the brush of new rows.</summary>
    private static readonly StyledProperty<IBrush?> AddedProperty = AvaloniaProperty.Register<ResultGrid, IBrush?>(nameof(Added));

    /// <summary>Identifies the brush of invalid values and deleted rows.</summary>
    private static readonly StyledProperty<IBrush?> DangerProperty = AvaloniaProperty.Register<ResultGrid, IBrush?>(nameof(Danger));

    /// <summary>Identifies the text size, which follows the preferences.</summary>
    private static readonly StyledProperty<double> TextSizeProperty = AvaloniaProperty.Register<ResultGrid, double>(nameof(TextSize), DefaultTextSize);

    /// <summary>Colors that follow the theme.</summary>
    private static readonly (StyledProperty<IBrush?> Property, string Key)[] Colors =
    [
        (SurfaceProperty, Palette.Surface),
        (StripeProperty, Palette.Stripe),
        (HeaderProperty, Palette.Header),
        (LineProperty, Palette.Line),
        (TextProperty, Palette.Text),
        (MutedProperty, Palette.Muted),
        (AccentProperty, Palette.Accent),
        (SelectionProperty, Palette.Selection),
        (ChangedProperty, Palette.Changed),
        (AddedProperty, Palette.Added),
        (DangerProperty, Palette.Danger),
    ];

    /// <summary>Widths and positions of the columns.</summary>
    private readonly GridColumns _columns = new();

    /// <summary>Displayed rows.</summary>
    private IRowSource? _source;

    /// <summary>Notifications of the displayed rows.</summary>
    private IDisposable? _changes;

    /// <summary>Column names of the present layout.</summary>
    private string[] _names = [];

    /// <summary>Rows known at the latest refresh.</summary>
    private int _rows;

    /// <summary>Scroll position.</summary>
    private Vector _offset;

    /// <summary>Selected cells.</summary>
    private GridRange _range;

    /// <summary>Position and selection to restore while the rows of a repeated query arrive, or null.</summary>
    private (Vector Offset, GridRange Range)? _restoring;

    /// <summary>One while a refresh waits for the interface thread.</summary>
    private int _refreshing;

    /// <summary>One when earlier rows were replaced since the latest refresh.</summary>
    private int _replaced;

    /// <summary>Initializes static members of the <see cref="ResultGrid"/> class.</summary>
    static ResultGrid()
    {
        AffectsRender<ResultGrid>([.. Array.ConvertAll(Colors, static color => color.Property), IsFocusedProperty]);
        FocusableProperty.OverrideDefaultValue<ResultGrid>(true);
        ClipToBoundsProperty.OverrideDefaultValue<ResultGrid>(true);
    }

    /// <summary>Gets notifications that the extent, viewport or position changed.</summary>
    internal Signal<Vector> Scrolled { get; } = new();

    /// <summary>Gets notifications that other cells are selected or the current cell moved.</summary>
    internal Signal<GridRange> Selected { get; } = new();

    /// <summary>Gets cells that should be shown in full.</summary>
    internal Signal<(string Name, object? Value)> Opened { get; } = new();

    /// <summary>Gets the reasons why a cell cannot be shown in full now.</summary>
    internal Signal<string> Refused { get; } = new();

    /// <summary>Gets requests to copy the selection.</summary>
    internal Signal<CopyStyle> Copying { get; } = new();

    /// <summary>Gets clicks on column names, and whether the column should be added to the present order. Without a subscriber a click selects the column.</summary>
    internal Signal<(int Column, bool Add)> HeaderPressed { get; } = new();

    /// <summary>Gets requests to change a cell while <see cref="IsEditable"/> is set.</summary>
    internal Signal<GridEdit> EditRequested { get; } = new();

    /// <summary>Gets the background.</summary>
    internal IBrush? Surface => GetValue(SurfaceProperty);

    /// <summary>Gets the alternating row background.</summary>
    internal IBrush? Stripe => GetValue(StripeProperty);

    /// <summary>Gets the header background.</summary>
    internal IBrush? Header => GetValue(HeaderProperty);

    /// <summary>Gets the divider brush.</summary>
    internal IBrush? Line => GetValue(LineProperty);

    /// <summary>Gets the text brush.</summary>
    internal IBrush? Text => GetValue(TextProperty);

    /// <summary>Gets the secondary text brush.</summary>
    internal IBrush? Muted => GetValue(MutedProperty);

    /// <summary>Gets the focus brush.</summary>
    internal IBrush? Accent => GetValue(AccentProperty);

    /// <summary>Gets the selection brush.</summary>
    internal IBrush? Selection => GetValue(SelectionProperty);

    /// <summary>Gets the brush of changed values.</summary>
    internal IBrush? Changed => GetValue(ChangedProperty);

    /// <summary>Gets the brush of new rows.</summary>
    internal IBrush? Added => GetValue(AddedProperty);

    /// <summary>Gets the brush of invalid values and deleted rows.</summary>
    internal IBrush? Danger => GetValue(DangerProperty);

    /// <summary>Gets the displayed rows, or null.</summary>
    internal IRowSource? Source => _source;

    /// <summary>Gets or sets the text size. Rows and columns grow with it.</summary>
    internal double TextSize
    {
        get => GetValue(TextSizeProperty);
        set => SetValue(TextSizeProperty, value);
    }

    /// <summary>Gets the height of a row.</summary>
    internal double RowHeight => Math.Round(TextSize * RowShare);

    /// <summary>Gets the height of the header.</summary>
    internal double HeaderHeight => Math.Round(TextSize * HeaderShare);

    /// <summary>Gets the selected cells.</summary>
    internal GridRange Range => _range;

    /// <summary>Gets the selected columns of the result in display order.</summary>
    internal int[] SelectedColumns => ModelColumns(_range.Left, Math.Min(_range.Right, _columns.Count - 1));

    /// <summary>Gets the number of times that other cells were selected. It stays the same when the grid only shortens the selection because rows at the end are gone.</summary>
    internal int Selections { get; private set; }

    /// <summary>Gets a value indicating whether nothing is selected until the user selects a cell.</summary>
    internal bool IsReleased { get; private set; }

    /// <summary>Gets the current row and column of the result, or null in an empty grid and while nothing is selected.</summary>
    internal (int Row, int Column)? Current => _rows == 0 || _columns.Count == 0 || IsReleased ? null : (_range.Row, _columns.Model(_range.Column));

    /// <summary>Gets the size of the scrollable cells.</summary>
    internal Size Extent => new(_columns.Total, _rows * RowHeight);

    /// <summary>Gets the size of the visible cell area.</summary>
    internal Size Viewport => new(Math.Max(0, Bounds.Width - Gutter), Math.Max(0, Bounds.Height - HeaderHeight));

    /// <summary>Gets or sets the scroll position, limited to the extent.</summary>
    internal Vector Offset
    {
        get => _offset;
        set
        {
            var limited = Limit(value);
            if (limited == _offset)
            {
                return;
            }

            _offset = limited;
            _restoring = null;
            MeasureVisible();
            Refresh();
        }
    }

    /// <summary>Gets or sets the sort marks in the header.</summary>
    internal IReadOnlyList<GridSort> Sorts
    {
        get;
        set
        {
            field = value;
            InvalidateVisual();
        }
    } = [];

    /// <summary>Gets or sets the state of cells and rows with unsaved changes, or null. Call <see cref="Visual.InvalidateVisual"/> when an answer changes.</summary>
    internal IGridMarks? Marks
    {
        get;
        set
        {
            field = value;
            InvalidateVisual();
        }
    }

    /// <summary>Gets or sets a value indicating whether the last column can use the free space beside it, for lists that end with a long text.</summary>
    internal bool WidensLast { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the rows stay where they are when the grid becomes lower, although the current one can go out of view.
    /// An open input always stays in view.
    /// </summary>
    internal bool StaysStill { get; set; }

    /// <summary>Gets the column layout.</summary>
    internal GridColumns Columns => _columns;

    /// <summary>Gets the width of the row number area.</summary>
    internal double Gutter { get; private set; }

    /// <summary>Gets the first and last visible row. The last one is smaller when there is none.</summary>
    internal (int First, int Last) VisibleRows =>
        ((int)(_offset.Y / RowHeight), Math.Min(_rows - 1, (int)((_offset.Y + Viewport.Height) / RowHeight)));

    /// <summary>Gets the visible columns that scroll.</summary>
    internal GridArea ScrolledArea
    {
        get
        {
            var frozen = _columns.FrozenWidth;
            var clip = new Rect(Gutter + frozen, HeaderHeight, Math.Max(0, Viewport.Width - frozen), Viewport.Height);
            return new(_columns.At(_offset.X + frozen), Math.Min(_columns.Count - 1, _columns.At(_offset.X + Viewport.Width)), Gutter - _offset.X, clip);
        }
    }

    /// <summary>Gets the columns that stay at the left.</summary>
    internal GridArea FrozenArea => new(0, _columns.Frozen - 1, Gutter, new(Gutter, HeaderHeight, Math.Min(_columns.FrozenWidth, Viewport.Width), Viewport.Height));

    /// <summary>Gets the columns that contain times.</summary>
    internal GridMoments Moments => Painter.Moments;

    /// <summary>Gets the object that draws the cells.</summary>
    private GridPainter Painter => field ??= new(this);

    /// <inheritdoc/>
    public void Dispose()
    {
        _changes?.Dispose();
        _source = null;
        Painter.Dispose();
        Scrolled.Dispose();
        Selected.Dispose();
        Opened.Dispose();
        Refused.Dispose();
        Copying.Dispose();
        HeaderPressed.Dispose();
        EditRequested.Dispose();
    }

    /// <inheritdoc/>
    public override void Render(DrawingContext context)
    {
        context.FillRectangle(Surface ?? Brushes.Transparent, new(Bounds.Size));
        if (_source is { } source && _columns.Count != 0)
        {
            Painter.Draw(context, source);
        }
    }

    /// <summary>Creates a grid whose colors follow the theme.</summary>
    /// <returns>The grid.</returns>
    internal static ResultGrid Create()
    {
        var grid = new ResultGrid();
        foreach (var (property, key) in Colors)
        {
            _ = Build.Paint(grid, property, key);
        }

        _ = Build.Paint(grid, TextSizeProperty, TextSizes.Grid);
        grid.AddHandler(ContextRequestedEvent, grid.OnContextRequested);
        return grid;
    }

    /// <summary>Shows another source.</summary>
    /// <param name="source">Rows, or null to clear the grid. The caller keeps the ownership and disposes a source only after another one is shown.</param>
    /// <param name="keepView">Whether to keep the position, selection and widths when the columns have the same names, as after running a query again.</param>
    internal void Show(IRowSource? source, bool keepView = false)
    {
        CloseEditor();
        _changes?.Dispose();
        _source = source;
        Painter.Clear();
        IsReleased = false;
        _restoring = (_offset, _range);
        if (!keepView || source is null || !_names.AsSpan().SequenceEqual(source.Columns.Current))
        {
            ResetLayout();
            Selections++;
            _range = default;
            _offset = default;
            _restoring = null;
            Sorts = [];
        }

        _changes = source?.Changed?.Subscribe(OnSourceChanged);
        Update();
        Selected.OnNext(_range);
    }

    /// <summary>Displays rows received since the previous call.</summary>
    internal void Update()
    {
        _rows = _source?.Count ?? 0;
        Gutter = Math.Ceiling(Math.Max(MinimumDigits, _rows.ToString(CultureInfo.InvariantCulture).Length) * TextSize * DigitWidth) + GridPainter.TotalPadding;
        if (_source is { } source)
        {
            _names = source.Columns.Current;
            for (var column = _columns.All; column < _names.Length; column++)
            {
                _columns.Add(Math.Clamp(NameWidth(column), GridColumns.Minimum, MaximumWidth));
            }
        }

        _columns.View = Viewport.Width;
        var (offset, range) = _restoring ?? (_offset, _range);
        _range = range.Within(_rows, _columns.Count);
        _offset = Limit(offset);
        MeasureArrived();
        Refresh();
    }

    /// <summary>Displays received rows and selects the same cells in the rows to which they moved. A current cell in view stays in view.</summary>
    /// <param name="range">Cells.</param>
    internal void Follow(GridRange range)
    {
        var (first, last) = VisibleRows;
        var isVisible = _range.Row >= first && _range.Row <= last;
        Update();
        SetRange(range.Within(_rows, _columns.Count));
        if (isVisible)
        {
            Reveal();
        }
    }

    /// <summary>Keeps the selected cells when their rows have other places. Nothing scrolls.</summary>
    /// <param name="anchor">New place of the row where the selection began.</param>
    /// <param name="row">New place of the current row.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void Follow(int anchor, int row) => SetRange((_range with { AnchorRow = anchor, Row = row }).Within(_rows, _columns.Count));

    /// <summary>Follows rows that others have moved, before <see cref="Update"/>. A grid at its top stays there, so that new rows are visible.</summary>
    /// <param name="rows">Number of rows that arrived before the present ones.</param>
    internal void Shift(int rows)
    {
        _range = new(Math.Max(0, _range.AnchorRow + rows), _range.AnchorColumn, Math.Max(0, _range.Row + rows), _range.Column);
        if (_offset.Y > 0)
        {
            _offset = _offset.WithY(Math.Max(0, _offset.Y + (rows * RowHeight)));
        }
    }

    /// <summary>Selects one cell and scrolls it into view.</summary>
    /// <param name="row">Row.</param>
    /// <param name="column">Column of the result.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void Select(int row, int column) => Select(row, _columns.PositionOf(column), false);

    /// <summary>Selects nothing, because the row that was selected does not exist any more. The next arrow key selects a cell at the same place.</summary>
    internal void Release()
    {
        if (IsReleased)
        {
            return;
        }

        var peer = ControlAutomationPeer.FromElement(this) as ResultGridPeer;
        var before = peer?.Value;
        IsReleased = true;

        // A key or a click with Shift must not select the cells between the lost row and the new one.
        _range = _range.MoveTo(_range.Row, _range.Column, false);
        InvalidateVisual();
        Selected.OnNext(_range);
        peer?.RaisePropertyChangedEvent(ValuePatternIdentifiers.ValueProperty, before, peer.Value);
    }

    /// <summary>Selects every cell.</summary>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void SelectAll() => SetRange(new(0, 0, Math.Max(0, _rows - 1), Math.Max(0, _columns.Count - 1)));

    /// <summary>Moves the current cell to a row and scrolls it into view.</summary>
    /// <param name="row">Zero-based row, limited to the existing ones.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void GoTo(int row) => Select(row, _range.Column, false);

    /// <summary>Selects the next loaded cell that contains a text, unless the user went on to another cell or started to type while it was searched.</summary>
    /// <param name="text">Text to find, ignoring case.</param>
    /// <param name="forward">Whether to search towards the end. Both directions continue at the other end.</param>
    /// <param name="cancellationToken">Stops the search.</param>
    /// <returns>Row of the cell, or a negative number when there is none.</returns>
    internal async Task<int> FindAsync(string text, bool forward, CancellationToken cancellationToken)
    {
        if (_source is not { } source || text.Length == 0 || _rows == 0)
        {
            return -1;
        }

        var (before, editor) = (_range, _editor);
        var search = new GridSearch(source, ModelColumns(0, _columns.Count - 1), text, forward);
        var found = await Task.Run(() => search.FindAsync(before.Row, before.Column, cancellationToken), cancellationToken);
        if (found is not { } cell || !ReferenceEquals(source, _source))
        {
            return -1;
        }

        if (_range == before && ReferenceEquals(_editor, editor))
        {
            Select(cell.Row, cell.Column, false);
        }

        return cell.Row;
    }

    /// <summary>Calculates statistics of the selected cells on a worker thread.</summary>
    /// <param name="cancellationToken">Stops the calculation.</param>
    /// <returns>The statistics, or null in an empty grid.</returns>
    internal async Task<GridSummary?> SummarizeAsync(CancellationToken cancellationToken)
    {
        if (_source is not { } source || _rows == 0)
        {
            return null;
        }

        var range = _range;
        var columns = SelectedColumns;
        return await Task.Run(() => GridSummary.ReadAsync(source, range, columns, cancellationToken), cancellationToken);
    }

    /// <summary>Describes the selected cells for the clipboard.</summary>
    /// <param name="style">Text format.</param>
    /// <returns>The request, or null in an empty grid and while nothing is selected.</returns>
    internal CopyRequest? CreateCopy(CopyStyle style) =>
        _source is { } source && Current is not null ? new(source, _range.Top, _range.Bottom, SelectedColumns, style) : null;

    /// <summary>Gets the top edge of a row.</summary>
    /// <param name="row">Row.</param>
    /// <returns>Position in the grid.</returns>
    internal double Top(int row) => HeaderHeight + (row * RowHeight) - _offset.Y;

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    protected override AutomationPeer OnCreateAutomationPeer() => new ResultGridPeer(this);

    /// <inheritdoc/>
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == TextSizeProperty)
        {
            ApplyTextSize();
        }

        if (change.Property != BoundsProperty)
        {
            return;
        }

        _columns.View = Viewport.Width;
        _offset = Limit(KeepCurrent(change.GetOldValue<Rect>().Height - HeaderHeight));
        MeasureVisible();
        Refresh();
    }

    /// <summary>Keeps the current row in view when the grid becomes lower, for example because buttons appear below it.</summary>
    /// <param name="height">Earlier height of the rows.</param>
    /// <returns>Position that shows the current row when it was visible before.</returns>
    private Vector KeepCurrent(double height)
    {
        var top = _range.Row * RowHeight;
        var wasVisible = top < _offset.Y + height && top + RowHeight > _offset.Y;
        var follows = wasVisible && (!StaysStill || _editor is not null);
        return follows && Viewport.Height < height ? _offset.WithY(Reveal(_offset.Y, top, RowHeight, Viewport.Height)) : _offset;
    }

    /// <summary>Schedules one refresh for any number of changes.</summary>
    /// <param name="first">First changed row, or <see cref="IRowSource.Everything"/>.</param>
    private void OnSourceChanged(int first)
    {
        if (first == IRowSource.Everything)
        {
            Volatile.Write(ref _replaced, 1);
        }

        if (Interlocked.Exchange(ref _refreshing, 1) == 0)
        {
            Dispatcher.UIThread.Post(ShowChanges);
        }
    }

    /// <summary>Displays changed rows.</summary>
    private void ShowChanges()
    {
        Volatile.Write(ref _refreshing, 0);
        if (_source is not { } source)
        {
            return;
        }

        if (Interlocked.Exchange(ref _replaced, 0) != 0)
        {
            Painter.Clear();
            if (!_names.AsSpan().SequenceEqual(source.Columns.Current))
            {
                ResetLayout();
            }
        }

        Update();
        Selected.OnNext(_range);
    }

    /// <summary>Measures the text again with another size. The order and visibility of the columns stay.</summary>
    private void ApplyTextSize()
    {
        CloseEditor();
        Painter.Dispose();
        _columns.Measure(column => Math.Clamp(NameWidth(column), GridColumns.Minimum, MaximumWidth));
        Update();
    }

    /// <summary>Forgets every column.</summary>
    private void ResetLayout()
    {
        _columns.Clear();
        _names = [];
    }

    /// <summary>Limits a scroll position to the extent.</summary>
    /// <param name="offset">Requested position.</param>
    /// <returns>Reachable position.</returns>
    private Vector Limit(Vector offset) => new(
        Math.Clamp(offset.X, 0, Math.Max(0, Extent.Width - Viewport.Width)),
        Math.Clamp(offset.Y, 0, Math.Max(0, Extent.Height - Viewport.Height)));

    /// <summary>Draws the grid again and tells scroll bars about its position.</summary>
    private void Refresh()
    {
        // A closed view can still be resized until the window removes it.
        if (Scrolled.IsDisposed)
        {
            return;
        }

        Scrolled.OnNext(_offset);
        InvalidateArrange();
        InvalidateVisual();
    }
}
