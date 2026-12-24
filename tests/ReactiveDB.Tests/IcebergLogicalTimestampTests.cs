// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks logical timestamp equality across Iceberg data formats.</summary>
public sealed class IcebergLogicalTimestampTests
{
    /// <summary>Whole Unix seconds at the ORC epoch.</summary>
    private const long OrcEpochSeconds = 1_420_070_400;

    /// <summary>Nanoseconds in one second.</summary>
    private const long NanosecondsPerSecond = 1_000_000_000;

    /// <summary>Equivalent instants compare and hash alike across all timestamp representations.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EqualInstants_AcrossRepresentations_HaveEqualHashes()
    {
        const int ticks = 1_234_567;
        const double eastern = 5.5;
        const int western = -8;
        const int nanos = ticks * 100;
        var utc = new DateTime(2015, 1, 1, 0, 0, 1, DateTimeKind.Utc).AddTicks(ticks);
        var instant = new DateTimeOffset(utc);
        object[] values =
        [
            utc,
            instant,
            instant.ToOffset(TimeSpan.FromHours(eastern)),
            instant.ToOffset(TimeSpan.FromHours(western)),
            new OrcTimestamp(1, nanos, true, null),
            new NanosecondTimestamp((((Int128)OrcEpochSeconds + 1) * NanosecondsPerSecond) + nanos, true),
        ];

        await AssertEquivalentAsync(values);
    }

    /// <summary>Checks a fractional instant before 1970, including the ORC epoch offset.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NegativeUnixEpoch_FractionalInstant_UsesFloorSecond()
    {
        const int halfSecond = 500;
        const int west = -3;
        const int fraction = 500_000_000;
        const long epochNanos = -1_500_000_000;
        var utc = new DateTime(1969, 12, 31, 23, 59, 58, DateTimeKind.Utc).AddMilliseconds(halfSecond);
        object[] values =
        [
            utc,
            new DateTimeOffset(utc).ToOffset(TimeSpan.FromHours(west)),
            new OrcTimestamp(-OrcEpochSeconds - 1, fraction, true, null),
            new NanosecondTimestamp(epochNanos, true),
        ];

        await AssertEquivalentAsync(values);
    }

    /// <summary>Checks that the entire ORC seconds range can be matched without overflow.</summary>
    /// <param name="seconds">The ORC seconds value.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(long.MinValue)]
    [Arguments(long.MaxValue)]
    public async Task ExtremeOrcSeconds_CompareWithNanosecondTimestamp(long seconds)
    {
        const int fraction = 123_456;
        var nanoseconds = (((Int128)seconds + OrcEpochSeconds) * NanosecondsPerSecond) + fraction;
        object[] values =
        [
            new OrcTimestamp(seconds, fraction, true, null),
            new NanosecondTimestamp(nanoseconds, true),
        ];

        await AssertEquivalentAsync(values);
    }

    /// <summary>Nanoseconds finer than a DateTime tick remain significant for equality.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DifferentNanoseconds_AreNotEqual()
    {
        const int lastFraction = 999_999_999;
        const int prior = -1_000_000_002;
        const int expected = -1_000_000_001;
        var exact = new IcebergEqualityKey([new OrcTimestamp(-OrcEpochSeconds - 1, lastFraction, true, null)]);
        var same = new IcebergEqualityKey([new NanosecondTimestamp(expected, true)]);
        var different = new IcebergEqualityKey([new NanosecondTimestamp(prior, true)]);
        var epoch = new IcebergEqualityKey([DateTime.UnixEpoch]);

        await Assert.That(exact.Equals(same)).IsTrue();
        await Assert.That(exact.GetHashCode()).IsEqualTo(same.GetHashCode());
        await Assert.That(exact.Equals(different)).IsFalse();
        await Assert.That(different.Equals(exact)).IsFalse();
        await Assert.That(exact.Equals(epoch)).IsFalse();
        await Assert.That(epoch.Equals(exact)).IsFalse();
    }

    /// <summary>Checks symmetric equality and equal hashes for each pair of representations.</summary>
    /// <param name="values">Representations of one instant.</param>
    /// <returns>Test completion.</returns>
    private static async Task AssertEquivalentAsync(object[] values)
    {
        foreach (var left in values)
        {
            foreach (var right in values)
            {
                var leftKey = new IcebergEqualityKey([left]);
                var rightKey = new IcebergEqualityKey([right]);
                await Assert.That(leftKey.Equals(rightKey)).IsTrue();
                await Assert.That(leftKey.GetHashCode()).IsEqualTo(rightKey.GetHashCode());
            }
        }
    }
}
