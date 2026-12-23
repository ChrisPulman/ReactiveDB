// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Immutable;

namespace ReactiveDB;

/// <summary>An immutable managed simple feature.</summary>
/// <param name="kind">Shape kind.</param>
/// <param name="dimension">Coordinate layout.</param>
/// <param name="coordinates">Positions for points and paths.</param>
/// <param name="children">Rings or component shapes.</param>
internal sealed class ManagedGeometry(GeometryKind kind, GeometryDimension dimension, ImmutableArray<GeometryCoordinate> coordinates, ImmutableArray<ManagedGeometry> children)
    : IComparable, IComparable<ManagedGeometry>, IEquatable<ManagedGeometry>
{
    /// <summary>Gets the shape kind.</summary>
    internal GeometryKind Kind { get; } = kind;

    /// <summary>Gets the coordinate layout.</summary>
    internal GeometryDimension Dimension { get; } = dimension;

    /// <summary>Gets the positions.</summary>
    internal ImmutableArray<GeometryCoordinate> Coordinates { get; } = coordinates.IsDefault ? [] : coordinates;

    /// <summary>Gets the components.</summary>
    internal ImmutableArray<ManagedGeometry> Children { get; } = children.IsDefault ? [] : children;

    /// <summary>Gets whether this shape has no components or positions.</summary>
    internal bool IsEmpty => Coordinates.IsEmpty && Children.IsEmpty;

    /// <inheritdoc/>
    public int CompareTo(ManagedGeometry? other)
    {
        if (other is null)
        {
            return 1;
        }

        var comparison = ((int)Kind).CompareTo((int)other.Kind);
        if (comparison == 0)
        {
            comparison = ((int)Dimension).CompareTo((int)other.Dimension);
        }

        return comparison == 0 ? CompareContents(other) : comparison;
    }

    /// <inheritdoc/>
    /// <exception cref="ArgumentException">The value is not a managed geometry.</exception>
    public int CompareTo(object? obj) => obj switch
    {
        null => 1,
        ManagedGeometry geometry => CompareTo(geometry),
        _ => throw new ArgumentException("Expected a managed geometry.", nameof(obj)),
    };

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public bool Equals(ManagedGeometry? other) => other is not null && CompareTo(other) == 0;

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public override bool Equals(object? obj) => obj is ManagedGeometry geometry && Equals(geometry);

    /// <inheritdoc/>
    public override string ToString() => WktGeometry.Format(this, CancellationToken.None);

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        HashCode hash = default;
        hash.Add(Kind);
        hash.Add(Dimension);
        foreach (var coordinate in Coordinates)
        {
            hash.Add(coordinate);
        }

        foreach (var child in Children)
        {
            hash.Add(child);
        }

        return hash.ToHashCode();
    }

    /// <summary>Compares coordinate and child sequences lexicographically.</summary>
    /// <param name="other">Geometry with matching kind and dimension.</param>
    /// <returns>Structural ordering.</returns>
    private int CompareContents(ManagedGeometry other)
    {
        for (var index = 0; index < Math.Min(Coordinates.Length, other.Coordinates.Length); index++)
        {
            var left = Coordinates[index];
            var right = other.Coordinates[index];
            var comparison = (left.X, left.Y, left.Z, left.M).CompareTo((right.X, right.Y, right.Z, right.M));
            if (comparison != 0)
            {
                return comparison;
            }
        }

        var length = Coordinates.Length.CompareTo(other.Coordinates.Length);
        return length == 0 ? CompareChildren(other) : length;
    }

    /// <summary>Compares ordered component geometries recursively.</summary>
    /// <param name="other">Geometry with matching coordinate sequence.</param>
    /// <returns>Component ordering.</returns>
    private int CompareChildren(ManagedGeometry other)
    {
        for (var index = 0; index < Math.Min(Children.Length, other.Children.Length); index++)
        {
            var comparison = Children[index].CompareTo(other.Children[index]);
            if (comparison != 0)
            {
                return comparison;
            }
        }

        return Children.Length.CompareTo(other.Children.Length);
    }
}
