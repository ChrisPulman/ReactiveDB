// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Guides;

/// <summary>Rectangle in the units of the data, which are degrees for positions on the earth.</summary>
/// <param name="Left">Smallest horizontal value.</param>
/// <param name="Bottom">Smallest vertical value.</param>
/// <param name="Right">Largest horizontal value.</param>
/// <param name="Top">Largest vertical value.</param>
internal readonly record struct MapBounds(double Left, double Bottom, double Right, double Top)
{
    /// <summary>Largest distance from the equator.</summary>
    private const double MaximumLatitude = 90;

    /// <summary>Largest distance from Greenwich.</summary>
    private const double MaximumLongitude = 180;

    /// <summary>Share of the way to the middle.</summary>
    private const double Half = 0.5;

    /// <summary>Gets a rectangle without any point.</summary>
    internal static MapBounds Empty { get; } = new(double.PositiveInfinity, double.PositiveInfinity, double.NegativeInfinity, double.NegativeInfinity);

    /// <summary>Gets the point in the middle.</summary>
    internal MapPoint Middle => new(double.Lerp(Left, Right, Half), double.Lerp(Bottom, Top, Half));

    /// <summary>Gets a value indicating whether there is no point.</summary>
    internal bool IsEmpty => Right < Left;

    /// <summary>Gets a value indicating whether every point can be a position on the earth in degrees.</summary>
    internal bool IsEarth => !IsEmpty && Left >= -MaximumLongitude && Right <= MaximumLongitude && Bottom >= -MaximumLatitude && Top <= MaximumLatitude;

    /// <summary>Adds a point.</summary>
    /// <param name="x">Horizontal value.</param>
    /// <param name="y">Vertical value.</param>
    /// <returns>The larger rectangle.</returns>
    internal MapBounds With(double x, double y) => new(Math.Min(Left, x), Math.Min(Bottom, y), Math.Max(Right, x), Math.Max(Top, y));

    /// <summary>Adds another rectangle.</summary>
    /// <param name="other">Rectangle.</param>
    /// <returns>The larger rectangle.</returns>
    internal MapBounds With(in MapBounds other) => new(Math.Min(Left, other.Left), Math.Min(Bottom, other.Bottom), Math.Max(Right, other.Right), Math.Max(Top, other.Top));

    /// <summary>Reports whether two rectangles touch.</summary>
    /// <param name="other">Rectangle.</param>
    /// <returns>Whether they have a point in common.</returns>
    internal bool Touches(in MapBounds other) => Left <= other.Right && other.Left <= Right && Bottom <= other.Top && other.Bottom <= Top;

    /// <summary>Cuts off what lies beyond the poles and the date line, where no position on the earth in degrees is.</summary>
    /// <returns>The smaller rectangle.</returns>
    internal MapBounds OnEarth() =>
        new(Math.Max(Left, -MaximumLongitude), Math.Max(Bottom, -MaximumLatitude), Math.Min(Right, MaximumLongitude), Math.Min(Top, MaximumLatitude));
}
