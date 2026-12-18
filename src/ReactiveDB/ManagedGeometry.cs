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
}
