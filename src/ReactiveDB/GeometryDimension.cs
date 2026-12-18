// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>The coordinate layout.</summary>
internal enum GeometryDimension
{
    /// <summary>The Planar layout.</summary>
    XY = 0,

    /// <summary>The Elevated layout.</summary>
    XYZ = 1,

    /// <summary>The Measured layout.</summary>
    XYM = 2,

    /// <summary>Elevated and measured.</summary>
    XYZM = 3,
}
