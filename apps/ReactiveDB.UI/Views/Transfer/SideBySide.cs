// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia;
using Avalonia.Controls;

namespace ReactiveDB.UI.Views.Transfer;

/// <summary>Places two parts beside each other when there is room, and one below the other when there is not.</summary>
internal sealed class SideBySide : Panel
{
    /// <summary>Width from which the parts are beside each other.</summary>
    private const double WideWidth = 700;

    /// <summary>Share of the first part.</summary>
    private const double FirstShare = 0.38;

    /// <summary>Space between the parts.</summary>
    private const double PartGap = 16;

    /// <summary>Creates the panel.</summary>
    /// <param name="first">Left or upper part.</param>
    /// <param name="second">Right or lower part.</param>
    /// <returns>The panel.</returns>
    internal static SideBySide Create(Control first, Control second)
    {
        var panel = new SideBySide();
        panel.Children.AddRange([first, second]);
        return panel;
    }

    /// <inheritdoc/>
    protected override Size MeasureOverride(Size availableSize)
    {
        var (first, second) = Areas(availableSize.Width, double.PositiveInfinity);
        Children[0].Measure(first.Size);
        Children[1].Measure(second.Size);
        var heights = (Children[0].DesiredSize.Height, Children[1].DesiredSize.Height);
        var height = IsWide(availableSize.Width) ? Math.Max(heights.Item1, heights.Item2) : heights.Item1 + PartGap + heights.Item2;
        return new(availableSize.Width, height);
    }

    /// <inheritdoc/>
    protected override Size ArrangeOverride(Size finalSize)
    {
        var (first, second) = Areas(finalSize.Width, Children[0].DesiredSize.Height);
        Children[0].Arrange(first.WithHeight(Children[0].DesiredSize.Height));
        Children[1].Arrange(second.WithHeight(Children[1].DesiredSize.Height));
        return finalSize;
    }

    /// <summary>Reports whether the parts fit beside each other.</summary>
    /// <param name="width">Available width.</param>
    /// <returns>Whether there is room.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static bool IsWide(double width) => width >= WideWidth;

    /// <summary>Computes the places of the parts.</summary>
    /// <param name="width">Available width.</param>
    /// <param name="height">Height of the first part.</param>
    /// <returns>Places.</returns>
    private static (Rect First, Rect Second) Areas(double width, double height)
    {
        if (!IsWide(width))
        {
            return (new(0, 0, width, height), new(0, double.IsInfinity(height) ? 0 : height + PartGap, width, height));
        }

        var first = Math.Floor((width - PartGap) * FirstShare);
        return (new(0, 0, first, height), new(first + PartGap, 0, width - first - PartGap, height));
    }
}
