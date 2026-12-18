// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks exact timestamp conversion.</summary>
public sealed class NanosecondTimestampTests
{
    /// <summary>Checks clock kinds, precision, range and legacy components.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Conversions()
    {
        const int SampleValueA = 1_000;
        const long SampleValueB = 1_704_070_800_000_000;
        const long SampleValueC = 1_704_141_296_123_456;
        const long SampleValueD = 1_735_599_600_000_000;
        const long SampleValueE = 2_440_589;
        const long SampleValueF = 253_402_225_200_000_000;
        const int SampleValueG = 27;
        const int SampleValueH = 28;
        const long SampleValueI = 86_400_000_000_000;
        const long SampleValueJ = 86_400_000_000_001;
        const long SampleValueK = 9_089_380_393_200_000_000;

        var utc = NanosecondTimestamp.FromDateTimeOffset(DateTimeOffset.UnixEpoch);
        var naive = NanosecondTimestamp.FromLocalDateTime(DateOnly.FromDateTime(DateTime.UnixEpoch), TimeOnly.MinValue);
        await Assert.That(utc.TryGetDateTimeOffset(out var instant)).IsTrue();
        await Assert.That(instant).IsEqualTo(DateTimeOffset.UnixEpoch);
        await Assert.That(naive.TryGetLocalDateTime(out var day, out var clock)).IsTrue();
        await Assert.That(day).IsEqualTo(DateOnly.FromDateTime(DateTime.UnixEpoch));
        await Assert.That(clock).IsEqualTo(TimeOnly.MinValue);
        await Assert.That(utc.TryGetLocalDateTime(out _, out _)).IsFalse();
        await Assert.That(naive.TryGetDateTimeOffset(out _)).IsFalse();
        await Assert.That(new NanosecondTimestamp(1, true).TryGetDateTimeOffset(out _)).IsFalse();
        await Assert.That(new NanosecondTimestamp(1, false).TryGetLocalDateTime(out _, out _)).IsFalse();

        foreach (var date in new[] { DateTime.MinValue, DateTime.MaxValue, DateTime.UnixEpoch, DateTime.SpecifyKind(DateTime.UnixEpoch, DateTimeKind.Unspecified) })
        {
            var stamp = NanosecondTimestamp.FromDateTime(date);
            await Assert.That(stamp.TryGetDateTime(out var actual)).IsTrue();
            await Assert.That(actual).IsEqualTo(date);
            await Assert.That(actual.Kind).IsEqualTo(date.Kind);
        }

        foreach (var nanos in new Int128[] { -1, 0, 1, -SampleValueA, SampleValueA, -SampleValueJ })
        {
            var stamp = new NanosecondTimestamp(nanos, false);
            var parts = stamp.ToJulianDay();
            await Assert.That(NanosecondTimestamp.FromJulianDay(parts.JulianDay, parts.NanosecondsOfDay, false)).IsEqualTo(stamp);
        }

        await Assert.That(new NanosecondTimestamp(-1, true).ToEpochMicroseconds()).IsEqualTo((Int128)(-1));
        foreach (var micros in new[] { SampleValueC, SampleValueB, SampleValueF, SampleValueD, SampleValueK })
        {
            var stamp = NanosecondTimestamp.FromEpochMicroseconds(micros, true);
            await Assert.That(stamp.ToEpochMicroseconds()).IsEqualTo((Int128)micros);
            var parts = stamp.ToJulianDay();
            await Assert.That(NanosecondTimestamp.FromJulianDay(parts.JulianDay, parts.NanosecondsOfDay, true)).IsEqualTo(stamp);
        }

        foreach (var nanos in new Int128[] { 1, Int128.MinValue + SampleValueH, Int128.MaxValue - SampleValueG })
        {
            await Assert.That(new NanosecondTimestamp(nanos, true).TryGetDateTime(out _)).IsFalse();
        }

        await Assert.That(static () => NanosecondTimestamp.FromDateTime(DateTime.SpecifyKind(DateTime.UnixEpoch, DateTimeKind.Local))).Throws<ArgumentException>();
        await Assert.That(static () => NanosecondTimestamp.FromJulianDay(-1, 0, false)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(static () => NanosecondTimestamp.FromJulianDay(0, -1, false)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(static () => NanosecondTimestamp.FromJulianDay(0, SampleValueI, false)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(static () => new NanosecondTimestamp(Int128.MaxValue, false).ToJulianDay()).Throws<OverflowException>();
        await Assert.That(static () => new NanosecondTimestamp(Int128.MinValue, false).ToJulianDay()).Throws<OverflowException>();
        await Assert.That(static () => new NanosecondTimestamp(-SampleValueE * (Int128)SampleValueI, false).ToJulianDay()).Throws<ArgumentOutOfRangeException>();
        await Assert.That(static () => NanosecondTimestamp.FromEpochMicroseconds(Int128.MaxValue, false)).Throws<OverflowException>();
        await Assert.That(static () => NanosecondTimestamp.FromEpochMicroseconds(Int128.MinValue, false)).Throws<OverflowException>();
    }
}
