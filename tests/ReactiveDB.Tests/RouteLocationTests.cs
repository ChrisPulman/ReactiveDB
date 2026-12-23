// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks planar route-location fractions.</summary>
public sealed class RouteLocationTests
{
    /// <summary>Locates projections along a route, including clamped endpoints and duplicate vertices.</summary>
    /// <param name="line">Route as WKT.</param>
    /// <param name="point">Point as WKT.</param>
    /// <param name="expected">Expected fraction of the route length.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("LINESTRING (0 0, 1e-320 0)", "POINT (1 1)", 1.0)]
    [Arguments("LINESTRING (0 0, 8 0)", "POINT (-3 2)", 0.0)]
    [Arguments("LINESTRING (0 0, 8 0)", "POINT (12 2)", 1.0)]
    [Arguments("LINESTRING (0 0, 8 0)", "POINT (2 3)", 0.25)]
    [Arguments("LINESTRING (0 0, 4 0, 4 4)", "POINT (6 2)", 0.75)]
    [Arguments("LINESTRING (0 0, 0 0, 4 0, 4 0, 4 4)", "POINT (6 2)", 0.75)]
    [Arguments("LINESTRING (0 0, 2 0, 2 2, 0 2, 0 0)", "POINT (1 1)", 0.125)]
    [Arguments("LINESTRING (2 3, 2 3)", "POINT (7 9)", 0.0)]
    public async Task LocatesClosestPosition(string line, string point, double expected)
    {
        var route = WktGeometry.Parse(line, CancellationToken.None);
        var location = WktGeometry.Parse(point, CancellationToken.None);

        await Assert.That(RouteLocation.Locate(route, location)).IsEqualTo(expected);
    }

    /// <summary>Returns null when either geometry is empty.</summary>
    /// <param name="line">Route as WKT.</param>
    /// <param name="point">Point as WKT.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("LINESTRING EMPTY", "POINT (1 1)")]
    [Arguments("LINESTRING (0 0, 2 0)", "POINT EMPTY")]
    [Arguments("LINESTRING EMPTY", "POINT EMPTY")]
    public async Task EmptyGeometryReturnsNull(string line, string point)
    {
        var route = WktGeometry.Parse(line, CancellationToken.None);
        var location = WktGeometry.Parse(point, CancellationToken.None);

        await Assert.That(RouteLocation.Locate(route, location)).IsNull();
    }
}
