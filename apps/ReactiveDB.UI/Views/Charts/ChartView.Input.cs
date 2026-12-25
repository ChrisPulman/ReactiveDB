// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia;
using Avalonia.Input;
using ReactiveDB.UI.Data.Charts;
using ReactiveDB.UI.Shell;

namespace ReactiveDB.UI.Views.Charts;

/// <content>Selects marks and zooms with the pointer and the keyboard.</content>
internal sealed partial class ChartView
{
    /// <summary>Smallest distance of a drag that zooms.</summary>
    private const double ShortestDrag = 6;

    /// <summary>Factor of one zoom step.</summary>
    private const double ZoomFactor = 0.6;

    /// <summary>Share of the visible part that one step moves.</summary>
    private const double PanShare = 0.25;

    /// <summary>Smallest visible share of the axis.</summary>
    private const double SmallestShare = 1e-7;

    /// <summary>Marks that Page Up and Page Down skip.</summary>
    private const int PageMarks = 10;

    /// <summary>Opacity of the dragged area.</summary>
    private const double DragOpacity = 0.18;

    /// <summary>One half of a length.</summary>
    private const double Half = 0.5;

    /// <summary>Start of a drag, or null.</summary>
    private double? _dragStart;

    /// <summary>Present end of a drag.</summary>
    private double _dragEnd;

    /// <summary>Whether the pointer moved far enough to zoom.</summary>
    private bool _isDragging;

    /// <inheritdoc/>
    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var place = e.GetPosition(this);
        if (_dragStart is { } start && CanZoom)
        {
            _dragEnd = place.X;
            _isDragging |= Math.Abs(place.X - start) >= ShortestDrag;
            _selectionLayer.InvalidateVisual();
        }

        if (!_isDragging)
        {
            Select(Arrange()?.Marks.Find(place));
        }
    }

    /// <inheritdoc/>
    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        if (!IsKeyboardFocusWithin || !_isDragging)
        {
            Select(null);
        }
    }

    /// <inheritdoc/>
    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            return;
        }

        _ = Focus(NavigationMethod.Pointer);
        if (e.ClickCount > 1)
        {
            Zoom(null);
            return;
        }

        _dragStart = e.GetPosition(this).X;
        _dragEnd = _dragStart.Value;
        e.Handled = true;
    }

    /// <inheritdoc/>
    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_isDragging && _dragStart is { } start && Arrange() is { } arranged)
        {
            var (from, to) = (arranged.Layout.Value(Math.Min(start, _dragEnd)), arranged.Layout.Value(Math.Max(start, _dragEnd)));
            EndDrag();
            Zoom(Whole(new(from, to)));
            return;
        }

        EndDrag();
    }

    /// <inheritdoc/>
    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        EndDrag();
    }

    /// <inheritdoc/>
    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);

        // Without a modifier the wheel scrolls the surrounding page.
        if (!Gestures.IsCommand(e.KeyModifiers) || Arrange() is not { } arranged)
        {
            return;
        }

        ZoomAround(arranged.Layout.Value(e.GetPosition(this).X), e.Delta.Y > 0 ? ZoomFactor : 1 / ZoomFactor);
        e.Handled = true;
    }

    /// <inheritdoc/>
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || Model is not { IsEmpty: false })
        {
            return;
        }

        e.Handled = Gestures.Common(e.KeyModifiers) switch
        {
            KeyModifiers.Control => Pan(e.Key),
            KeyModifiers.None or KeyModifiers.Shift => Move(e.Key) || ZoomKey(e.Key),
            _ => false,
        };
    }

    /// <summary>Determines whether an arrow key leads to another series, or to another row of cells.</summary>
    /// <param name="model">Chart.</param>
    /// <param name="key">Key.</param>
    /// <returns><see langword="false"/> when the key leads to the next mark of the same series.</returns>
    private static bool IsAcross(ChartModel model, Key key) => model switch
    {
        { Settings.Kind: ChartKind.HeatMap } => key is Key.Up or Key.Down,
        { Series.Length: 1 } => false,

        // The bars of one series lie below each other.
        { Settings.Kind: ChartKind.HorizontalBar } => key is Key.Left or Key.Right,
        _ => key is Key.Up or Key.Down,
    };

    /// <summary>Selects the next cell with the same horizontal place.</summary>
    /// <param name="points">Cells in rows.</param>
    /// <param name="hit">Present cell.</param>
    /// <param name="step">Direction in the list of cells.</param>
    /// <returns>The next cell, or the present one at the end.</returns>
    private static ChartHit NextCell(ChartPoint[] points, ChartHit hit, int step)
    {
        for (var index = hit.Index + step; index >= 0 && index < points.Length; index += step)
        {
            if (points[index].X >= points[hit.Index].X && points[index].X <= points[hit.Index].X)
            {
                return new(0, index);
            }
        }

        return hit;
    }

    /// <summary>Ends a drag without a zoom.</summary>
    private void EndDrag()
    {
        _dragStart = null;
        _isDragging = false;
        _selectionLayer.InvalidateVisual();
    }

    /// <summary>Extends a part to whole groups.</summary>
    /// <param name="range">Visible part.</param>
    /// <returns>The part, limited to the axis.</returns>
    private ChartRange? Whole(ChartRange range)
    {
        if (Model is not { } model)
        {
            return null;
        }

        if (model.X.Kind is AxisKind.Category)
        {
            range = new(Math.Round(range.From) - Half, Math.Round(range.To) + Half);
        }

        range = new(Math.Max(model.X.Minimum, range.From), Math.Min(model.X.Maximum, range.To));
        return range.From <= model.X.Minimum && range.To >= model.X.Maximum && !model.IsCondensed ? null : range;
    }

    /// <summary>Enlarges or shrinks the visible part.</summary>
    /// <param name="center">Value that keeps its place.</param>
    /// <param name="factor">Factor of the visible length.</param>
    private void ZoomAround(double center, double factor)
    {
        if (!CanZoom || Arrange() is not { } arranged)
        {
            return;
        }

        var axis = arranged.Layout.Horizontal.Axis;
        if (factor > 1 && Range is null)
        {
            return;
        }

        var all = Model!.X;
        var range = new ChartRange(center - ((center - axis.Minimum) * factor), center + ((axis.Maximum - center) * factor));
        Zoom(factor > 1 && range.Length >= all.Length && !Model.IsCondensed ? null : Whole(range));
    }

    /// <summary>Handles the keys that zoom.</summary>
    /// <param name="key">Key.</param>
    /// <returns>Whether the key was used.</returns>
    private bool ZoomKey(Key key)
    {
        if (Arrange() is not { } arranged)
        {
            return false;
        }

        var axis = arranged.Layout.Horizontal.Axis;
        var center = _selected is { } hit && Model is { } model ? model.Series[hit.Series].Points[hit.Index].X : axis.Minimum + (axis.Length * Half);
        switch (key)
        {
            case Key.OemPlus or Key.Add:
            {
                ZoomAround(center, ZoomFactor);
                return true;
            }

            case Key.OemMinus or Key.Subtract:
            {
                ZoomAround(center, 1 / ZoomFactor);
                return true;
            }

            case Key.D0 or Key.NumPad0:
            {
                Zoom(null);
                return true;
            }

            case Key.Escape when _selected is not null:
            {
                Select(null);
                return true;
            }

            case Key.Escape when Range is not null:
            {
                Zoom(null);
                return true;
            }

            default:
            {
                return false;
            }
        }
    }

    /// <summary>Moves the visible part.</summary>
    /// <param name="key">Left or right arrow.</param>
    /// <returns>Whether the key was used.</returns>
    private bool Pan(Key key)
    {
        if (key is not (Key.Left or Key.Right) || Range is not { } range || Model is not { } model)
        {
            return false;
        }

        var distance = range.Length * PanShare * (key is Key.Left ? -1 : 1);
        distance = model.X.Kind is AxisKind.Category ? Math.Round(distance) + Math.Sign(distance) : distance;
        Zoom(new(range.From + distance, range.To + distance));
        return true;
    }

    /// <summary>Selects another mark with the keyboard.</summary>
    /// <param name="key">Key.</param>
    /// <returns>Whether the key was used.</returns>
    private bool Move(Key key)
    {
        var step = key switch
        {
            Key.Left or Key.Up => -1,
            Key.Right or Key.Down => 1,
            Key.PageUp => -PageMarks,
            Key.PageDown => PageMarks,
            Key.Home => int.MinValue,
            Key.End => int.MaxValue,
            _ => 0,
        };
        if (step == 0 || Model is not { } model)
        {
            return false;
        }

        var hit = _selected ?? new ChartHit(0, -1);
        Select(IsAcross(model, key) ? Across(model, hit, step) : Along(model, hit, step));
        return true;
    }

    /// <summary>Selects the next mark of the same series.</summary>
    /// <param name="model">Chart.</param>
    /// <param name="hit">Present mark.</param>
    /// <param name="step">Marks to move.</param>
    /// <returns>A visible mark with a value, or the present one at the end.</returns>
    private ChartHit? Along(ChartModel model, ChartHit hit, int step)
    {
        var points = model.Series[hit.Series].Points;

        // From an end of the series the search goes back to the first visible value.
        var direction = step is int.MinValue or int.MaxValue ? -Math.Sign(step) : Math.Sign(step);
        var index = (int)Math.Clamp((long)hit.Index + step, 0, points.Length - 1);
        while (index >= 0 && index < points.Length && !CanSelect(points[index]))
        {
            index += direction;
        }

        return index >= 0 && index < points.Length ? new(hit.Series, index) : _selected;
    }

    /// <summary>Determines whether a mark can be selected.</summary>
    /// <param name="point">Mark.</param>
    /// <returns>Whether it has a value in the visible part.</returns>
    private bool CanSelect(in ChartPoint point) => point.IsFilled && Range?.Contains(point.X) != false;

    /// <summary>Selects the mark of another series, or of another row of cells, at the same place.</summary>
    /// <param name="model">Chart.</param>
    /// <param name="hit">Present mark.</param>
    /// <param name="step">Direction.</param>
    /// <returns>The nearest mark with a value, or the present one at the end.</returns>
    private ChartHit? Across(ChartModel model, ChartHit hit, int step)
    {
        if (hit.Index < 0)
        {
            return Along(model, hit, 1);
        }

        if (model.Settings.Kind is ChartKind.HeatMap)
        {
            return NextCell(model.Series[0].Points, hit, model.Y.Kind is AxisKind.Category ? step : -step);
        }

        var place = model.Series[hit.Series].Points[hit.Index].X;
        for (var series = hit.Series + step; series >= 0 && series < model.Series.Length; series += step)
        {
            var points = model.Series[series].Points;
            var index = Array.FindIndex(points, point => point.IsFilled && point.X >= place);
            if (index >= 0)
            {
                return new(series, index);
            }
        }

        return hit;
    }

    /// <summary>Draws the dragged area.</summary>
    /// <param name="canvas">Destination.</param>
    /// <param name="layout">Arranged chart.</param>
    /// <param name="theme">Colors.</param>
    private void PaintDrag(DrawingCanvas canvas, ChartLayout layout, ChartTheme theme)
    {
        if (!_isDragging || _dragStart is not { } start)
        {
            return;
        }

        var plot = layout.Plot;
        var (from, to) = (Math.Clamp(Math.Min(start, _dragEnd), plot.X, plot.Right), Math.Clamp(Math.Max(start, _dragEnd), plot.X, plot.Right));
        canvas.Rectangle(new(from, plot.Y, to - from, plot.Height), ChartTheme.Fade(theme.Accent, DragOpacity));
        canvas.Line(new(from, plot.Y), new(from, plot.Bottom), theme.Accent, 1);
        canvas.Line(new(to, plot.Y), new(to, plot.Bottom), theme.Accent, 1);
    }
}
