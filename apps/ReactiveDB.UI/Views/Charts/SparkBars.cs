// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using ReactiveDB.UI.Data.Charts;

namespace ReactiveDB.UI.Views.Charts;

/// <summary>Draws the distribution of a column without axes.</summary>
/// <param name="heights">Height of each bar as a share of the highest one.</param>
internal sealed class SparkBars(double[] heights) : Control
{
    /// <summary>Largest number of frequent values.</summary>
    private const int MostValues = 12;

    /// <summary>Widest bar.</summary>
    private const double WidestBar = 9;

    /// <summary>Lowest visible bar.</summary>
    private const double Lowest = 1.5;

    /// <summary>Space between bars.</summary>
    private const double Space = 1;

    /// <summary>Color of the bars.</summary>
    private static readonly StyledProperty<IBrush?> FillProperty = AvaloniaProperty.Register<SparkBars, IBrush?>(nameof(Fill));

    /// <summary>Gets the color of the bars.</summary>
    private IBrush? Fill => GetValue(FillProperty);

    /// <inheritdoc/>
    public override void Render(DrawingContext context)
    {
        if (Fill is not { } brush || heights.Length == 0)
        {
            return;
        }

        var step = Math.Min(WidestBar, Bounds.Width / heights.Length);
        for (var index = 0; index < heights.Length; index++)
        {
            var height = heights[index] <= 0 ? 0 : Math.Max(Lowest, heights[index] * Bounds.Height);
            context.FillRectangle(brush, new(index * step, Bounds.Height - height, Math.Max(1, step - Space), height));
        }
    }

    /// <summary>Creates the drawing of a column.</summary>
    /// <param name="column">Summary.</param>
    /// <returns>The drawing, or null when no value repeats.</returns>
    internal static SparkBars? Create(ColumnSummary column)
    {
        var counts = Counts(column);
        var highest = 0D;
        foreach (var count in counts)
        {
            highest = Math.Max(highest, count);
        }

        return highest <= 0 ? null : Build.Paint(new SparkBars(Array.ConvertAll(counts, count => count / highest)), FillProperty, Palette.Series[0]);
    }

    /// <inheritdoc/>
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == FillProperty)
        {
            InvalidateVisual();
        }
    }

    /// <summary>Finds the counts to draw.</summary>
    /// <param name="column">Summary.</param>
    /// <returns>The distribution, or the most frequent values when one repeats.</returns>
    private static double[] Counts(ColumnSummary column) => column switch
    {
        { Histogram: { IsEmpty: false } chart } => Array.ConvertAll(chart.Series[0].Points, static point => point.Y),
        { Top: [{ Count: > 1 }, ..] top } => Array.ConvertAll(top[..Math.Min(MostValues, top.Length)], static value => (double)value.Count),
        _ => [],
    };
}
