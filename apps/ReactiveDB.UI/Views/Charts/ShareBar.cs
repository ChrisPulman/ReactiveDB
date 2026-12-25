// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace ReactiveDB.UI.Views.Charts;

/// <summary>Draws a share as a thin bar.</summary>
/// <param name="share">Part of one.</param>
internal sealed class ShareBar(double share) : Control
{
    /// <summary>Lowest visible width.</summary>
    private const double Narrowest = 2;

    /// <summary>Share of the height that rounds the ends.</summary>
    private const float Half = 0.5F;

    /// <summary>Color of the bar.</summary>
    private static readonly StyledProperty<IBrush?> FillProperty = AvaloniaProperty.Register<ShareBar, IBrush?>(nameof(Fill));

    /// <summary>Gets the color of the bar.</summary>
    private IBrush? Fill => GetValue(FillProperty);

    /// <inheritdoc/>
    public override void Render(DrawingContext context)
    {
        if (Fill is { } brush)
        {
            context.FillRectangle(brush, new(0, 0, Math.Max(Narrowest, Bounds.Width * Math.Min(1, share)), Bounds.Height), (float)Bounds.Height * Half);
        }
    }

    /// <summary>Creates a bar.</summary>
    /// <param name="share">Part of one.</param>
    /// <param name="height">Height.</param>
    /// <returns>The bar in the color of the first series.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static ShareBar Create(double share, double height) => Build.Paint(new ShareBar(share) { Height = height }, FillProperty, Palette.Series[0]);

    /// <inheritdoc/>
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == FillProperty)
        {
            InvalidateVisual();
        }
    }
}
