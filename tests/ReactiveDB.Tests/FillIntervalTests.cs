// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks calendar interval fill interpolation.</summary>
public sealed class FillIntervalTests
{
    /// <summary>Two interval units.</summary>
    private const int Two = 2;

    /// <summary>Three interval units.</summary>
    private const int Three = 3;

    /// <summary>Four interval units.</summary>
    private const int Four = 4;

    /// <summary>Six interval units.</summary>
    private const int Six = 6;

    /// <summary>Eight interval units.</summary>
    private const int Eight = 8;

    /// <summary>Ten interval units.</summary>
    private const int Ten = 10;

    /// <summary>HalfMonth interval units.</summary>
    private const int HalfMonth = 15;

    /// <summary>Preserves independent calendar components.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Components()
    {
        var result = (Interval)FillProbe.Mid(new Interval(0, Two, Four), new Interval(Four, Six, Eight))!;
        await Assert.That(result.Months).IsEqualTo(Two);
        await Assert.That(result.Days).IsEqualTo(Four);
        await Assert.That(result.Microseconds).IsEqualTo((long)Six);
    }

    /// <summary>Rounds each component midpoint to the nearest even integer.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task EvenMidpoints()
    {
        var result = (Interval)FillProbe.Mid(new Interval(-Three, 0, 1), new Interval(0, 1, Two))!;
        await Assert.That(result.Months).IsEqualTo(-Two);
        await Assert.That(result.Days).IsEqualTo(0);
        await Assert.That(result.Microseconds).IsEqualTo((long)Two);
    }

    /// <summary>Uses normalized interval magnitude for ordering coordinates.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task IntervalCoordinates()
    {
        var result = (Interval)FillProbe.At(
            [new Interval(0, 0, 0), new Interval(0, HalfMonth, 0), new Interval(1, 0, 0)],
            [new Interval(Two, Four, Six), null, new Interval(Six, Eight, Ten)],
            1)!;
        await Assert.That(result.Months).IsEqualTo(Four);
        await Assert.That(result.Days).IsEqualTo(Six);
        await Assert.That(result.Microseconds).IsEqualTo((long)Eight);
    }
}
