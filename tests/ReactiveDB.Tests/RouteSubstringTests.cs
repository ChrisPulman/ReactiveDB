// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks fractional route substring extraction.</summary>
public sealed class RouteSubstringTests
{
    /// <summary>Extracts paths using fractions of their planar lengths.</summary>
    /// <param name="input">The input line.</param>
    /// <param name="start">The starting fraction.</param>
    /// <param name="end">The ending fraction.</param>
    /// <param name="expected">The expected geometry text.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("LINESTRING (0 0, 4 0, 4 4)", 0.0, 1.0, "LINESTRING (0 0, 4 0, 4 4)")]
    [Arguments("LINESTRING (0 0, 8 0)", 0.25, 0.75, "LINESTRING (2 0, 6 0)")]
    [Arguments("LINESTRING (0 0, 4 0, 4 4)", 0.25, 0.75, "LINESTRING (2 0, 4 0, 4 2)")]
    [Arguments("LINESTRING (0 0, 4 0, 4 4)", 0.5, 1.0, "LINESTRING (4 0, 4 4)")]
    [Arguments("LINESTRING (1 2, 1 2)", 0.0, 1.0, "POINT (1 2)")]
    [Arguments("LINESTRING EMPTY", 0.0, 1.0, "LINESTRING EMPTY")]
    [Arguments("LINESTRING (0 0, 4 0, 4 4)", 0.75, 0.75, "POINT (4 2)")]
    [Arguments("LINESTRING ZM (0 0 10 20, 8 0 18 36)", 0.25, 0.75, "LINESTRING ZM (2 0 12 24, 6 0 16 32)")]
    [Arguments("LINESTRING ZM (0 0 10 20, 8 0 18 36)", 0.5, 0.5, "POINT ZM (4 0 14 28)")]
    public async Task Substring_ExtractsExpectedGeometry(string input, double start, double end, string expected)
    {
        var line = WktGeometry.Parse(input, CancellationToken.None);

        var result = RouteExtraction.Substring(line, start, end);

        await Assert.That(WktGeometry.Format(result, CancellationToken.None)).IsEqualTo(expected);
    }
}
