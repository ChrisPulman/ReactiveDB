// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks temporal sample interpolation in SQL FILL windows.</summary>
public sealed class FillDateTests
{
    /// <summary>Second time step.</summary>
    private const int Two = 2;

    /// <summary>Third time step.</summary>
    private const int Three = 3;

    /// <summary>Fourth time step.</summary>
    private const int Four = 4;

    /// <summary>Interpolates and extrapolates dates separately for each partition.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DateSamples()
    {
        const int year = 2024;
        const int secondMonth = 2;
        var january = new DateOnly(year, 1, 1);
        var february = new DateOnly(year, secondMonth, 1);
        await GroupingAssertions.CheckAsync(
            "SELECT fill(v) OVER (PARTITION BY p ORDER BY x) FROM (VALUES "
            + "('a',0,NULL),('a',1,DATE '2024-01-02'),('a',2,NULL),('a',3,DATE '2024-01-04'),('a',4,NULL),"
            + "('b',0,NULL),('b',1,DATE '2024-02-02'),('b',2,NULL),('b',3,DATE '2024-02-04'),('b',4,NULL)) t(p,x,v) ORDER BY p,x",
            [[january], [january.AddDays(1)], [january.AddDays(Two)], [january.AddDays(Three)], [january.AddDays(Four)],
             [february], [february.AddDays(1)], [february.AddDays(Two)], [february.AddDays(Three)], [february.AddDays(Four)]]);
    }

    /// <summary>Preserves timestamp values and fills both edges with descending window order.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task TimestampSamplesDescending()
    {
        const int year = 2024;
        var midnight = new DateTime(year, 1, 1, 0, 0, 0, DateTimeKind.Unspecified);
        await GroupingAssertions.CheckAsync(
            "SELECT fill(v) OVER (ORDER BY x DESC) FROM (VALUES "
            + "(0,NULL),(1,TIMESTAMP '2024-01-01 01:00:00'),(2,NULL),"
            + "(3,TIMESTAMP '2024-01-01 03:00:00'),(4,NULL)) t(x,v) ORDER BY x",
            [[midnight], [midnight.AddHours(1)], [midnight.AddHours(Two)], [midnight.AddHours(Three)], [midnight.AddHours(Four)]]);
    }
}
