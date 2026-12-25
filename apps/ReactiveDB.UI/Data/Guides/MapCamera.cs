// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Guides;

/// <summary>Part of the map that is visible.</summary>
/// <param name="Middle">Position of the data in the middle of the view.</param>
/// <param name="Scale">Pixels for each vertical unit.</param>
/// <param name="Stretch">Factor that makes horizontal units as long as vertical ones.</param>
/// <param name="Width">Width of the view in pixels.</param>
/// <param name="Height">Height of the view in pixels.</param>
internal readonly record struct MapCamera(MapPoint Middle, double Scale, double Stretch, double Width, double Height)
{
    /// <summary>Space beside and between the shapes and the edges in pixels.</summary>
    private const double Margins = 56;

    /// <summary>Size of a map with only one point, in units.</summary>
    private const double SmallestSize = 0.02;

    /// <summary>Largest number of times that the complete map can be enlarged.</summary>
    private const double MaximumZoom = 1_000_000;

    /// <summary>Smallest part of the size of the complete map.</summary>
    private const double Half = 0.5;

    /// <summary>Gets the visible rectangle.</summary>
    internal MapBounds Bounds
    {
        get
        {
            var (first, last) = (ToMap(new(0, 0)), ToMap(new(Width, Height)));
            return new(first.X, last.Y, last.X, first.Y);
        }
    }

    /// <summary>Shows a whole layer.</summary>
    /// <param name="layer">Shapes.</param>
    /// <param name="width">Width of the view.</param>
    /// <param name="height">Height of the view.</param>
    /// <returns>The view.</returns>
    internal static MapCamera Fit(MapLayer layer, double width, double height)
    {
        var (bounds, stretch) = (layer.Bounds, layer.Stretch);
        if (bounds.IsEmpty || width <= 0 || height <= 0)
        {
            return new(default, 1, 1, width, height);
        }

        var across = Math.Max(SmallestSize, (bounds.Right - bounds.Left) * stretch);
        var up = Math.Max(SmallestSize, bounds.Top - bounds.Bottom);
        var scale = Math.Min(Math.Max(1, width - Margins) / across, Math.Max(1, height - Margins) / up);
        return new(bounds.Middle, scale, stretch, width, height);
    }

    /// <summary>Converts a position of the data into pixels.</summary>
    /// <param name="point">Position of the data.</param>
    /// <returns>Pixels from the left and from the top.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal MapPoint ToScreen(in MapPoint point) => new(((point.X - Middle.X) * Stretch * Scale) + (Width * Half), (Height * Half) - ((point.Y - Middle.Y) * Scale));

    /// <summary>Converts pixels into a position of the data.</summary>
    /// <param name="point">Pixels from the left and from the top.</param>
    /// <returns>Position of the data.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal MapPoint ToMap(in MapPoint point) => new(((point.X - (Width * Half)) / (Stretch * Scale)) + Middle.X, (((Height * Half) - point.Y) / Scale) + Middle.Y);

    /// <summary>Moves the map.</summary>
    /// <param name="across">Pixels to the right.</param>
    /// <param name="down">Pixels to the bottom.</param>
    /// <returns>The moved view.</returns>
    internal MapCamera Move(double across, double down) => this with { Middle = new(Middle.X - (across / (Stretch * Scale)), Middle.Y + (down / Scale)) };

    /// <summary>Enlarges or reduces the map while one position stays where it is.</summary>
    /// <param name="factor">Factor.</param>
    /// <param name="fixedPoint">Pixels of the position that stays.</param>
    /// <param name="whole">View of the whole map, which limits the size.</param>
    /// <returns>The changed view.</returns>
    internal MapCamera Zoom(double factor, in MapPoint fixedPoint, in MapCamera whole)
    {
        var before = ToMap(fixedPoint);
        var scaled = this with { Scale = Math.Clamp(Scale * factor, whole.Scale * Half, whole.Scale * MaximumZoom) };
        var after = scaled.ToMap(fixedPoint);
        return scaled with { Middle = new(Middle.X + before.X - after.X, Middle.Y + before.Y - after.Y) };
    }

    /// <summary>Changes the size of the view while its middle stays.</summary>
    /// <param name="width">Width.</param>
    /// <param name="height">Height.</param>
    /// <returns>The changed view.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal MapCamera Resize(double width, double height) => this with { Width = width, Height = height };
}
