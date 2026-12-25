// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace ReactiveDB.UI.Views.Charts;

/// <summary>Draws the last numbers of a tile as a line without axes.</summary>
internal sealed class TrendLine : Control
{
    /// <summary>Thickness of the line.</summary>
    private const double Thickness = 2;

    /// <summary>Radius of the present value.</summary>
    private const double Radius = 3;

    /// <summary>Color of the line.</summary>
    private static readonly StyledProperty<IBrush?> StrokeProperty = AvaloniaProperty.Register<TrendLine, IBrush?>(nameof(Stroke));

    /// <summary>Displayed numbers.</summary>
    private IReadOnlyList<double> _values = [];

    /// <summary>Gets the color of the line.</summary>
    private IBrush? Stroke => GetValue(StrokeProperty);

    /// <inheritdoc/>
    public override void Render(DrawingContext context)
    {
        if (Stroke is not { } brush || _values.Count <= 1 || Bounds.Width <= Radius + Radius || Bounds.Height <= Radius + Radius)
        {
            return;
        }

        var (lowest, highest) = (double.MaxValue, double.MinValue);
        foreach (var value in _values)
        {
            lowest = Math.Min(lowest, value);
            highest = Math.Max(highest, value);
        }

        var pen = new Pen(brush, Thickness, lineCap: PenLineCap.Round);
        var last = Place(0, lowest, highest);
        for (var index = 1; index < _values.Count; index++)
        {
            var next = Place(index, lowest, highest);
            context.DrawLine(pen, last, next);
            last = next;
        }

        context.DrawEllipse(brush, null, last, Radius, Radius);
    }

    /// <summary>Creates an empty line.</summary>
    /// <returns>The drawing.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static TrendLine Create() => Build.Paint(new TrendLine { IsHitTestVisible = false }, StrokeProperty, Palette.Series[0]);

    /// <summary>Shows other numbers.</summary>
    /// <param name="values">Numbers from the oldest to the present one.</param>
    internal void Show(IReadOnlyList<double> values)
    {
        _values = values;
        InvalidateVisual();
    }

    /// <inheritdoc/>
    protected override Size MeasureOverride(Size availableSize) => new(0, double.IsFinite(availableSize.Height) ? availableSize.Height : 0);

    /// <inheritdoc/>
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == StrokeProperty)
        {
            InvalidateVisual();
        }
    }

    /// <summary>Finds the place of a number.</summary>
    /// <param name="index">Position of the number.</param>
    /// <param name="lowest">Lowest number.</param>
    /// <param name="highest">Highest number.</param>
    /// <returns>The place in the control.</returns>
    private Point Place(int index, double lowest, double highest)
    {
        const double middle = 0.5;
        var share = highest > lowest ? (_values[index] - lowest) / (highest - lowest) : middle;
        var area = Bounds.Size.Deflate(new(Radius));
        return new(Radius + (area.Width * index / (_values.Count - 1)), Radius + (area.Height * (1 - share)));
    }
}
