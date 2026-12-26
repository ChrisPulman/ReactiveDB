// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using ReactiveDB.UI.Data.Results;
using ReactiveDB.UI.State.Charts;

namespace ReactiveDB.UI.Views.Charts;

/// <summary>Content of a tile: a number, a chart or a grid.</summary>
internal sealed class TileBody : Panel, IDisposable
{
    /// <summary>Size of a number.</summary>
    private const double NumberSize = 34;

    /// <summary>Largest height of a number with the space around its digits.</summary>
    private const double NumberHeight = 46;

    /// <summary>Largest height of a trend.</summary>
    private const double TrendHeight = 60;

    /// <summary>Height from which a trend fits below its number.</summary>
    private const double TallHeight = 120;

    /// <summary>Space between a number and the trend beside it.</summary>
    private const double SideGap = 16;

    /// <summary>How the rows are shown.</summary>
    private readonly TileKind _kind;

    /// <summary>Text of a number.</summary>
    private readonly TextBlock _number = Build.Label(string.Empty);

    /// <summary>Change of a number.</summary>
    private readonly TextBlock _change = Build.Label(string.Empty, Palette.Muted);

    /// <summary>Earlier numbers.</summary>
    private readonly TrendLine _trend = TrendLine.Create();

    /// <summary>Rows of a grid, or null.</summary>
    private RowList? _rows;

    /// <summary>Grid, or null.</summary>
    private GridPanel? _grid;

    /// <summary>Whether the user has chosen the selected cells. Otherwise the first row stays selected, whichever it is.</summary>
    private bool _isChosen;

    /// <summary>Number of selections in the grid when its rows were shown.</summary>
    private int _selections;

    /// <summary>Initializes a new instance of the <see cref="TileBody"/> class.</summary>
    /// <param name="kind">How the rows are shown.</param>
    private TileBody(TileKind kind) => _kind = kind;

    /// <summary>Gets the chart, or null for other tiles.</summary>
    internal ChartView? Chart { get; private set; }

    /// <summary>Gets the grid, or null for other tiles.</summary>
    internal ResultGrid? Grid => _grid?.Grid;

    /// <summary>Gets the text of the number.</summary>
    internal string Number => _number.Text ?? string.Empty;

    /// <inheritdoc/>
    public void Dispose()
    {
        _grid?.Dispose();
        _rows?.Dispose();
    }

    /// <summary>Creates the content.</summary>
    /// <param name="kind">How the rows are shown.</param>
    /// <param name="report">Receives short outcomes.</param>
    /// <returns>The content without rows.</returns>
    internal static TileBody Create(TileKind kind, Action<string> report)
    {
        var body = new TileBody(kind);
        body.Arrange(report);
        return body;
    }

    /// <summary>Shows other rows.</summary>
    /// <param name="result">Rows.</param>
    internal void Show(TileResult result)
    {
        switch (_kind)
        {
            case TileKind.Number:
            {
                _number.Text = result.Number ?? "No value";
                _change.Text = TileText.Trend(result);
                _trend.Show(result.Trend);
                break;
            }

            case TileKind.Chart:
            {
                // A chart keeps the visible part that the user chose.
                Chart!.Show(result.Chart, Chart.Range);
                break;
            }

            default:
            {
                ShowRows(result);
                break;
            }
        }
    }

    /// <summary>Creates the controls of the kind.</summary>
    /// <param name="report">Receives short outcomes.</param>
    private void Arrange(Action<string> report)
    {
        switch (_kind)
        {
            case TileKind.Number:
            {
                _number.FontSize = NumberSize;
                _number.FontWeight = FontWeight.SemiBold;
                _change.FontSize = ChartFont.Small;
                _trend.MaxHeight = TrendHeight;
                _trend.VerticalAlignment = VerticalAlignment.Bottom;
                var number = new Viewbox { Child = _number, StretchDirection = StretchDirection.DownOnly, HorizontalAlignment = HorizontalAlignment.Left, MaxHeight = NumberHeight };
                var text = new StackPanel { Spacing = Build.Gap, Children = { number, _change } };
                var layout = new DockPanel { VerticalSpacing = Build.Gap, HorizontalSpacing = SideGap };
                layout.Children.Add(Build.Docked(text, Dock.Left));
                layout.Children.Add(_trend);
                SizeChanged += (_, e) => DockPanel.SetDock(text, e.NewSize.Height < TallHeight ? Dock.Left : Dock.Top);
                Children.Add(layout);
                break;
            }

            case TileKind.Chart:
            {
                Chart = ChartView.Create();
                Children.Add(Chart);
                break;
            }

            default:
            {
                _grid = GridPanel.Create(report);
                _grid.Grid.AddHandler(PointerPressedEvent, (_, _) => _isChosen = true, RoutingStrategies.Bubble, true);
                Children.Add(_grid);
                break;
            }
        }
    }

    /// <summary>Shows rows in the grid and keeps its place.</summary>
    /// <param name="result">Rows.</param>
    private void ShowRows(TileResult result)
    {
        var (grid, earlier) = (Grid!, _rows);
        if (earlier is null || !earlier.Columns.Current.AsSpan().SequenceEqual(result.Columns))
        {
            _rows = new(result.Columns);
            _rows.Replace(result.Rows);
            grid.Show(_rows);
            earlier?.Dispose();
            _isChosen = false;
        }
        else if (_isChosen || grid.Selections != _selections)
        {
            _isChosen = true;
            TileRows.Replace(grid, earlier, result.Rows);
        }
        else
        {
            earlier.Replace(result.Rows);
            grid.Update();
        }

        _selections = grid.Selections;
    }
}
