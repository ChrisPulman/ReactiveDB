// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks point extraction along managed routes.</summary>
public sealed class RoutePointTests
{
    /// <summary>Locates points by cumulative planar length, including endpoints and bends.</summary>
    /// <param name="line">Input route in WKT.</param>
    /// <param name="fraction">Fraction of the total route length.</param>
    /// <param name="expected">Expected point in WKT.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("LINESTRING (0 0, 3 0, 3 4)", 0D, "POINT (0 0)")]
    [Arguments("LINESTRING (0 0, 3 0, 3 4)", 1D, "POINT (3 4)")]
    [Arguments("LINESTRING (0 0, 3 0, 3 4)", 0.5D, "POINT (3 0.5)")]
    [Arguments("LINESTRING (0 0, 0 0, 4 0, 4 0, 4 4)", 0.5D, "POINT (4 0)")]
    [Arguments("LINESTRING (0 0, 0 0, 4 0, 4 0, 4 4)", 0.75D, "POINT (4 2)")]
    [Arguments("LINESTRING EMPTY", 0.5D, "POINT EMPTY")]
    [Arguments("LINESTRING ZM EMPTY", 0.5D, "POINT ZM EMPTY")]
    [Arguments("LINESTRING ZM (0 0 10 20, 4 0 18 36)", 0.5D, "POINT ZM (2 0 14 28)")]
    [Arguments("LINESTRING ZM (1 2 3 4, 1 2 9 10)", 0.5D, "POINT ZM (1 2 3 4)")]
    [Arguments("LINESTRING ZM (1 2 3 4, 1 2 9 10)", 1D, "POINT ZM (1 2 3 4)")]
    public async Task ExtractsPoint(string line, double fraction, string expected)
    {
        var route = WktGeometry.Parse(line, CancellationToken.None);
        var point = RouteExtraction.Point(route, fraction);

        await Assert.That(point).IsEqualTo(WktGeometry.Parse(expected, CancellationToken.None));
    }
}
