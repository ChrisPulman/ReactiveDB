// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Media;
using ReactiveDB.UI.Data.Charts;

namespace ReactiveDB.UI.Views.Charts;

/// <summary>Shows a chart. The pointer or the arrow keys select a mark, a drag or plus and minus zoom.</summary>
internal sealed partial class ChartView : Panel
{
    /// <summary>Identifies the background, which follows the theme and receives the pointer.</summary>
    private static readonly StyledProperty<IBrush?> SurfaceProperty = AvaloniaProperty.Register<ChartView, IBrush?>(nameof(Surface));

    /// <summary>Layer of the marks.</summary>
    private readonly ChartLayer _marksLayer;

    /// <summary>Layer of the selection.</summary>
    private readonly ChartLayer _selectionLayer;

    /// <summary>Arranged chart for the present size, or null.</summary>
    private ChartLayout? _layout;

    /// <summary>Places of the marks.</summary>
    private ChartMarks? _marks;

    /// <summary>Selected mark, or null.</summary>
    private ChartHit? _selected;

    /// <summary>Colors of the present theme.</summary>
    private ChartTheme? _theme;

    /// <summary>Initializes a new instance of the <see cref="ChartView"/> class.</summary>
    private ChartView()
    {
        _marksLayer = new(PaintMarks) { IsHitTestVisible = false };
        _selectionLayer = new(PaintSelection) { IsHitTestVisible = false };
        Children.AddRange([_marksLayer, _selectionLayer]);
        Focusable = true;
        ClipToBounds = true;
    }

    /// <summary>Gets the chart, or null.</summary>
    internal ChartModel? Model { get; private set; }

    /// <summary>Gets the visible part of the horizontal axis, or null for all of it.</summary>
    internal ChartRange? Range { get; private set; }

    /// <summary>Gets the selected mark in words.</summary>
    internal string SelectionText => Model is { } model && _selected is { } hit ? ChartInfo.Describe(model, hit) : string.Empty;

    /// <summary>Gets or sets the action after the visible part changed.</summary>
    internal Action<ChartRange?>? RangeChanged { get; set; }

    /// <summary>Gets a value indicating whether the horizontal axis can be enlarged.</summary>
    internal bool CanZoom => Model is { IsEmpty: false, Settings.Kind: not (ChartKind.Pie or ChartKind.HorizontalBar or ChartKind.HeatMap) };

    /// <summary>Gets the background.</summary>
    private IBrush? Surface => GetValue(SurfaceProperty);

    /// <summary>Creates a chart that follows the theme.</summary>
    /// <returns>The control.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static ChartView Create() => Build.Paint(new ChartView(), SurfaceProperty, Palette.Surface);

    /// <summary>Shows a chart. The selected mark stays selected when the chart still has it.</summary>
    /// <param name="model">Chart, or null for an empty area.</param>
    /// <param name="range">Visible part, or null for all of it.</param>
    internal void Show(ChartModel? model, ChartRange? range = null)
    {
        var before = SelectionText;
        var same = Model is { } earlier && model is not null && _selected is { } hit ? ChartInfo.Find(earlier, hit, model) : null;
        Model = model;
        Range = range;
        _selected = same is { } mark && CanSelect(model!.Series[mark.Series].Points[mark.Index]) ? mark : null;
        Refresh();
        Announce(before);
    }

    /// <summary>Shows a part of the horizontal axis.</summary>
    /// <param name="range">Visible part, or null for all of it.</param>
    internal void Zoom(ChartRange? range)
    {
        if (Range == range || Model is not { } model)
        {
            return;
        }

        if (range is { } part && (part.Length < model.X.Length * SmallestShare || (model.X.Kind is AxisKind.Category && part.Length < 1)))
        {
            return;
        }

        Range = range;
        if (_selected is { } hit && !CanSelect(model.Series[hit.Series].Points[hit.Index]))
        {
            Select(null);
        }

        Refresh();
        RangeChanged?.Invoke(range);
    }

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    protected override AutomationPeer OnCreateAutomationPeer() => new ChartPeer(this);

    /// <inheritdoc/>
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == SurfaceProperty)
        {
            Background = Surface;
            Refresh();
        }
        else if (change.Property == BoundsProperty)
        {
            Refresh();
        }
    }

    /// <summary>Arranges the chart again before the next frame.</summary>
    private void Refresh()
    {
        _layout = null;
        _marks = null;
        _theme = null;
        _marksLayer.InvalidateVisual();
        _selectionLayer.InvalidateVisual();
    }

    /// <summary>Selects a mark and tells assistive technology its value.</summary>
    /// <param name="hit">Mark, or null.</param>
    private void Select(ChartHit? hit)
    {
        if (_selected == hit)
        {
            return;
        }

        var before = SelectionText;
        _selected = hit;
        _selectionLayer.InvalidateVisual();
        Announce(before);
    }

    /// <summary>Tells assistive technology the value of the selected mark when it is another one.</summary>
    /// <param name="before">Earlier text.</param>
    private void Announce(string before)
    {
        var text = SelectionText;
        if (text != before)
        {
            ControlAutomationPeer.FromElement(this)?.RaisePropertyChangedEvent(ValuePatternIdentifiers.ValueProperty, before, text);
        }
    }

    /// <summary>Arranges the chart for the present size.</summary>
    /// <returns>The layout and the places of the marks, or null without a chart.</returns>
    private (ChartLayout Layout, ChartMarks Marks)? Arrange()
    {
        if (Model is not { } model || Bounds.Width <= 0 || Bounds.Height <= 0)
        {
            return null;
        }

        _layout ??= new(model, new(Bounds.Size, Range: Range));
        _marks ??= new(_layout);
        return (_layout, _marks);
    }

    /// <summary>Draws the chart.</summary>
    /// <param name="context">Destination.</param>
    private void PaintMarks(DrawingContext context)
    {
        if (Arrange() is { } arranged)
        {
            ChartPainter.Paint(new DrawingCanvas(context), arranged.Layout, _theme ??= ChartTheme.For(ActualThemeVariant));
        }
    }

    /// <summary>Draws the selection.</summary>
    /// <param name="context">Destination.</param>
    private void PaintSelection(DrawingContext context)
    {
        if (Arrange() is not { } arranged)
        {
            return;
        }

        var canvas = new DrawingCanvas(context);
        var theme = _theme ??= ChartTheme.For(ActualThemeVariant);
        PaintDrag(canvas, arranged.Layout, theme);
        if (_selected is { } hit && !_isDragging)
        {
            ChartTooltip.Paint(canvas, arranged.Layout, arranged.Marks, hit, theme);
        }
    }
}
