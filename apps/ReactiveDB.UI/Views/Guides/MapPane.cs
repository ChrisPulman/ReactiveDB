// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Media;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Guides;

namespace ReactiveDB.UI.Views.Guides;

/// <summary>Shows the rows of a result on a map without a background, with their values below it.</summary>
internal sealed class MapPane : UserControl, IDisposable
{
    /// <summary>Name of the view beside the grid.</summary>
    internal const string Title = "Map";

    /// <summary>Largest number of values that describe a shape.</summary>
    private const int MaximumValues = 12;

    /// <summary>Largest number of characters of one value.</summary>
    private const int MaximumText = 80;

    /// <summary>Row of the values, below the map.</summary>
    private const int DetailsRow = 2;

    /// <summary>Largest height of the values.</summary>
    private const double DetailsHeight = 76;

    /// <summary>Largest share of the height for the values, so that the map stays usable in a small window.</summary>
    private const double DetailsShare = 0.25;

    /// <summary>Largest number of lines of the summary.</summary>
    private const int SummaryLines = 2;

    /// <summary>Space around the texts.</summary>
    private static readonly Avalonia.Thickness Space = new(10, 6);

    /// <summary>Stops the read when the view is removed.</summary>
    private readonly CancellationTokenSource _closing = new();

    /// <summary>Draws the shapes.</summary>
    private readonly MapView _map;

    /// <summary>What the map shows.</summary>
    private readonly TextBlock _summary = Build.Text("Reading positions…", Palette.Muted);

    /// <summary>Values of the selected shape.</summary>
    private readonly SelectableTextBlock _details = new() { TextWrapping = TextWrapping.Wrap };

    /// <summary>Columns with the shapes.</summary>
    private readonly ComboBox _columns = new();

    /// <summary>Shown rows.</summary>
    private ResultContext _context;

    /// <summary>Columns whose shapes are visible, or null before the first ones.</summary>
    private MapColumns? _drawn;

    /// <summary>Initializes a new instance of the <see cref="MapPane"/> class.</summary>
    /// <param name="context">Rows.</param>
    private MapPane(ResultContext context)
    {
        _context = context;
        _map = MapView.Create(Describe);
    }

    /// <summary>Gets the map.</summary>
    internal MapView Map => _map;

    /// <summary>Gets the completion of the latest read.</summary>
    internal Task Ready { get; private set; } = Task.CompletedTask;

    /// <inheritdoc/>
    public void Dispose()
    {
        _closing.Cancel();
        _closing.Dispose();
        _map.Show(MapLayer.Empty);
    }

    /// <summary>Reports whether a result has positions.</summary>
    /// <param name="context">Rows.</param>
    /// <returns>Whether to offer the map.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static bool Applies(ResultContext context) => Find(context).Count != 0;

    /// <summary>Creates the map.</summary>
    /// <param name="context">Rows.</param>
    /// <returns>The control.</returns>
    internal static MapPane Create(ResultContext context)
    {
        var pane = new MapPane(context);
        var columns = Find(context);
        pane._columns.ItemsSource = columns;
        pane._columns.SelectedIndex = 0;
        pane._columns.IsVisible = columns.Count > 1;
        pane._columns.SelectionChanged += (_, _) => pane.Read();
        pane._map.Selection = pane.ShowDetails;
        AutomationProperties.SetName(pane._columns, "Columns with the positions");
        AutomationProperties.SetLiveSetting(pane._details, AutomationLiveSetting.Polite);
        AutomationProperties.SetLiveSetting(pane._summary, AutomationLiveSetting.Polite);
        _ = Build.Paint(pane._details, TextBlock.ForegroundProperty, Palette.Text);
        var actions = Build.Row(
            pane._columns,
            Build.IconAction(StreamGeometry.Parse("M11 5H13V11H19V13H13V19H11V13H5V11H11Z"), "Zoom in (+ or mouse wheel)", () => pane._map.Zoom(MapView.ZoomStep)),
            Build.IconAction(StreamGeometry.Parse("M5 11H19V13H5Z"), "Zoom out (- or mouse wheel)", () => pane._map.Zoom(1 / MapView.ZoomStep)),
            Build.IconAction(StreamGeometry.Parse("M3 3H9V5H5V9H3ZM15 3H21V9H19V5H15ZM3 15H5V19H9V21H3ZM19 15H21V21H15V19H19Z"), "Show everything (Home)", pane._map.ShowAll));
        pane._summary.VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center;
        pane._summary.MaxLines = SummaryLines;
        pane._summary.TextTrimming = TextTrimming.CharacterEllipsis;
        pane._summary[!ToolTip.TipProperty] = pane._summary[!TextBlock.TextProperty];
        var top = new DockPanel { HorizontalSpacing = Build.Gap, Margin = Space };
        top.Children.AddRange([Build.Docked(actions, Dock.Left), pane._summary]);
        var details = new ScrollViewer { Content = pane._details, MaxHeight = DetailsHeight, Padding = Space };

        // The order of the controls is the order of the Tab key: columns and actions, map, details.
        var layout = new Grid { RowDefinitions = new("Auto,*,Auto") };
        layout.Children.AddRange([top, Build.Placed(pane._map, 1, 0), Build.Placed(details, DetailsRow, 0)]);
        layout.SizeChanged += (_, e) => details.MaxHeight = Math.Min(DetailsHeight, e.NewSize.Height * DetailsShare);
        pane.Content = layout;
        pane.ShowDetails();
        pane.Read();
        return pane;
    }

    /// <summary>Shows the rows of a repeated query. The chosen columns, the visible part and the selected shape stay.</summary>
    /// <param name="context">Rows with the same column names.</param>
    internal void Update(ResultContext context)
    {
        _context = context;
        var (columns, present, chosen) = (Find(context), (IReadOnlyList<MapColumns>)_columns.ItemsSource!, _columns.SelectedItem as MapColumns);
        var (isSame, selected) = (present.Count == columns.Count, 0);
        for (var index = 0; index < columns.Count; index++)
        {
            isSame &= index < present.Count && columns[index] == present[index];
            selected = columns[index] == chosen ? index : selected;
        }

        if (isSame)
        {
            Read();
            return;
        }

        // The new choice starts the read.
        _columns.ItemsSource = columns;
        _columns.IsVisible = columns.Count > 1;
        _columns.SelectedIndex = selected;
    }

    /// <summary>Finds the columns with positions.</summary>
    /// <param name="context">Rows.</param>
    /// <returns>The columns.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static IReadOnlyList<MapColumns> Find(ResultContext context) => MapColumns.Find(context.Columns.Current, context.Rows.Count, context.Rows.Row);

    /// <summary>Reads the shapes of the selected columns.</summary>
    private void Read() => Ready = ReadAsync();

    /// <summary>Reads the shapes of the selected columns and shows them.</summary>
    /// <returns>Completion of the read. A failure is shown.</returns>
    private async Task ReadAsync()
    {
        if (_columns.SelectedItem is not MapColumns columns)
        {
            return;
        }

        var (token, context) = (_closing.Token, _context);
        try
        {
            var layer = await Task.Run(() => MapLayer.ReadAsync(context.Rows, columns, token), token);
            if (token.IsCancellationRequested || !IsPresent())
            {
                return;
            }

            _map.Show(layer, columns == _drawn);
            _drawn = columns;
            _summary.Text = _context.IsTruncated ? $"{MapText.Summary(layer)} The result has more rows than were read." : MapText.Summary(layer);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            // The view is removed.
        }
        catch (Exception error)
        {
            if (IsPresent())
            {
                _summary.Text = State.ErrorText.For(error);
            }
        }

        bool IsPresent() => ReferenceEquals(columns, _columns.SelectedItem) && ReferenceEquals(context, _context);
    }

    /// <summary>Shows the values of the selected shape.</summary>
    private void ShowDetails() => _details.Text = _map.Selected is { } shape
        ? Describe(shape, ", ")
        : "Click a shape to see its row, or press Page Down for the next one. Drag the map to move it.";

    /// <summary>Lists the values of the row of a shape.</summary>
    /// <param name="shape">Shape.</param>
    /// <param name="separator">Text between the values.</param>
    /// <returns>Names and values.</returns>
    private string Describe(MapShape shape, string separator)
    {
        var text = new StringBuilder($"Row {(shape.Row + 1).ToString("N0", CultureInfo.CurrentCulture)}");
        if (_context.Rows.Row(shape.Row) is not { } values)
        {
            return text.ToString();
        }

        var names = _context.Columns.Current;
        for (var index = 0; index < Math.Min(MaximumValues, Math.Min(names.Length, values.Length)); index++)
        {
            var value = values[index] is null ? "null" : CellText.Preview(values[index]);
            _ = text.Append(separator).Append(names[index]).Append(": ").Append(value.Length > MaximumText ? $"{value.AsSpan(0, MaximumText)}…" : value);
        }

        return text.ToString();
    }
}
