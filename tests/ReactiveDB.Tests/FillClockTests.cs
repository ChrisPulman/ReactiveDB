// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks interpolation of clock values and clock coordinates.</summary>
public sealed class FillClockTests
{
    /// <summary>Interpolates clock samples to the exact tick.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ClockSamplesRetainTicks()
    {
        const int twoTicks = 2;
        const int noonHour = 12;
        var time = TimeOnly.FromTimeSpan(TimeSpan.FromHours(noonHour));
        var duration = TimeSpan.FromHours(-1);

        await Assert.That(FillProbe.Mid(time, time.Add(TimeSpan.FromTicks(twoTicks)))).IsEqualTo(time.Add(TimeSpan.FromTicks(1)));
        await Assert.That(FillProbe.Mid(duration, duration.Add(TimeSpan.FromTicks(twoTicks)))).IsEqualTo(duration.Add(TimeSpan.FromTicks(1)));
    }

    /// <summary>Measures clock coordinates in ticks when finding a fractional position.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ClockCoordinatesRetainTicks()
    {
        const int fourTicks = 4;
        const int eight = 8;
        const int two = 2;
        const int noonHour = 12;
        var time = TimeOnly.FromTimeSpan(TimeSpan.FromHours(noonHour));
        var duration = TimeSpan.FromHours(-1);
        object?[] samples = [0L, null, (long)eight];

        var timeResult = FillProbe.At([time, time.Add(TimeSpan.FromTicks(1)), time.Add(TimeSpan.FromTicks(fourTicks))], samples, 1);
        var durationResult = FillProbe.At([duration, duration.Add(TimeSpan.FromTicks(1)), duration.Add(TimeSpan.FromTicks(fourTicks))], samples, 1);

        await Assert.That(timeResult).IsEqualTo((long)two);
        await Assert.That(durationResult).IsEqualTo((long)two);
    }

    /// <summary>Preserves the left date-time kind during interpolation.</summary>
    /// <param name="kind">The kind of the left anchor.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(DateTimeKind.Unspecified)]
    [Arguments(DateTimeKind.Utc)]
    [Arguments(DateTimeKind.Local)]
    public async Task DateTimeRetainsKind(DateTimeKind kind)
    {
        const int twoTicks = 2;
        var start = DateTime.SpecifyKind(DateTime.UnixEpoch, kind);
        var result = await Assert.That(FillProbe.Mid(start, start.AddTicks(twoTicks))).IsTypeOf<DateTime>();

        await Assert.That(result.Ticks).IsEqualTo(start.AddTicks(1).Ticks);
        await Assert.That(result.Kind).IsEqualTo(kind);
    }

    /// <summary>Interpolates instants in UTC while retaining the left anchor offset.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DateTimeOffsetRetainsLeftOffset()
    {
        const int leftHours = 2;
        const int rightHours = -5;
        const int twoTicks = 2;
        var left = DateTimeOffset.UnixEpoch.ToOffset(TimeSpan.FromHours(leftHours));
        var right = left.AddTicks(twoTicks).ToOffset(TimeSpan.FromHours(rightHours));
        var result = await Assert.That(FillProbe.Mid(left, right)).IsTypeOf<DateTimeOffset>();

        await Assert.That(result.UtcTicks).IsEqualTo(left.UtcTicks + 1);
        await Assert.That(result.Offset).IsEqualTo(left.Offset);
    }
}
