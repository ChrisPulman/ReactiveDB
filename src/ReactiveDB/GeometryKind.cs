// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>The supported simple feature shapes.</summary>
internal enum GeometryKind
{
    /// <summary>A position.</summary>
    Point = 0,

    /// <summary>A path.</summary>
    LineString = 1,

    /// <summary>A surface with rings.</summary>
    Polygon = 2,

    /// <summary>The Positions layout.</summary>
    MultiPoint = 3,

    /// <summary>The Paths layout.</summary>
    MultiLineString = 4,

    /// <summary>The Surfaces layout.</summary>
    MultiPolygon = 5,

    /// <summary>Mixed shapes.</summary>
    GeometryCollection = 6,
}
