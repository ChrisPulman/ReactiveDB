// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>An immutable position.</summary>
/// <param name="X">Horizontal ordinate.</param>
/// <param name="Y">Vertical ordinate.</param>
/// <param name="Z">Elevation.</param>
/// <param name="M">Measure.</param>
internal readonly record struct GeometryCoordinate(double X, double Y, double Z, double M);
