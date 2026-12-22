// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies offset clock fill interpolation.</summary>
public sealed class FillOffsetTests
{
    /// <summary>Interpolates UTC values and preserves the left offset.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task RetainsLeftOffset()
    {
        var a = TimeWithOffset.Parse("12:00+02");
        var b = TimeWithOffset.Parse("14:00+01");
        await Assert.That(FillProbe.Mid(a, b)).IsEqualTo((object)TimeWithOffset.Parse("13:30+02"));
    }

    /// <summary>Rounds a half microsecond to the nearest even microsecond.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task RoundsMicroseconds()
    {
        const int two = 2;
        await Assert.That(FillProbe.Mid(new TimeWithOffset(0, 0), new TimeWithOffset(1, 0))).IsEqualTo((object)new TimeWithOffset(0, 0));
        await Assert.That(FillProbe.Mid(new TimeWithOffset(1, 0), new TimeWithOffset(two, 0))).IsEqualTo((object)new TimeWithOffset(two, 0));
    }

    /// <summary>Leaves an unrepresentable left-offset result null.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task RejectsOutOfRangeLocalClock()
    {
        const int hour = 3600;
        await Assert.That(FillProbe.Mid(new TimeWithOffset(0, 0), new TimeWithOffset(0, hour))).IsNull();
    }
}
