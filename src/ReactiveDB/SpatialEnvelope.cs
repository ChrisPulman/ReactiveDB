// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>A finite closed two dimensional envelope. The default value is the origin point.</summary>
[System.Diagnostics.DebuggerDisplay("{MinX}, {MinY}, {MaxX}, {MaxY}")]
public readonly record struct SpatialEnvelope
{
    /// <summary>Initializes a new instance of the <see cref="SpatialEnvelope"/> struct.</summary>
    /// <param name="minX">Minimum X.</param>
    /// <param name="minY">Minimum Y.</param>
    /// <param name="maxX">Maximum X.</param>
    /// <param name="maxY">Maximum Y.</param>
    /// <exception cref="ArgumentException">A coordinate is nonfinite.</exception>
    public SpatialEnvelope(double minX, double minY, double maxX, double maxY)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan(minX, maxX);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(minY, maxY);
        if (!double.IsFinite(minX) || !double.IsFinite(minY) || !double.IsFinite(maxX) || !double.IsFinite(maxY))
        {
            throw new ArgumentException("Envelope coordinates must be finite.");
        }

        MinX = minX;
        MinY = minY;
        MaxX = maxX;
        MaxY = maxY;
    }

    /// <summary>Gets the minimum horizontal coordinate.</summary>
    public double MinX { get; }

    /// <summary>Gets the minimum vertical coordinate.</summary>
    public double MinY { get; }

    /// <summary>Gets the maximum horizontal coordinate.</summary>
    public double MaxX { get; }

    /// <summary>Gets the maximum vertical coordinate.</summary>
    public double MaxY { get; }

    /// <summary>Tests inclusive envelope intersection.</summary>
    /// <param name="other">Other envelope.</param>
    /// <returns>Whether bounds intersect.</returns>
    public bool Intersects(SpatialEnvelope other) =>
        MinX <= other.MaxX && MaxX >= other.MinX && MinY <= other.MaxY && MaxY >= other.MinY;
}
