// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies exact temporal integer lane conversions.</summary>
public sealed class SqlTemporalLaneTests
{
    /// <summary>Preserves CLR date values on both sides of the epoch.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task Date_RoundTripsClrBoundaries()
    {
        foreach (var date in new[] { DateOnly.MinValue, DateOnly.FromDateTime(DateTime.UnixEpoch.AddDays(-1)), DateOnly.FromDateTime(DateTime.UnixEpoch), DateOnly.MaxValue })
        {
            var lane = SqlTemporalLane.Encode(date);
            await Assert.That(lane).IsEqualTo((long)date.DayNumber - SqlExtendedTemporal.UnixDayNumber);
            await Assert.That(SqlTemporalLane.Decode(lane, SqlVectorizedKind.Date)).IsEqualTo((object)date);
        }
    }

    /// <summary>Preserves microseconds and floors negative fractional microseconds.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task Timestamp_UsesEpochMicroseconds()
    {
        const long minimum = -62_135_596_800_000_000;
        const long maximum = 253_402_300_799_999_999;
        foreach (var count in new long[] { minimum, -1, 0, 1, maximum })
        {
            var timestamp = new DateTime(DateTime.UnixEpoch.Ticks + (count * TimeSpan.TicksPerMicrosecond), DateTimeKind.Unspecified);
            await Assert.That(SqlTemporalLane.Encode(timestamp)).IsEqualTo(count);
            await Assert.That(SqlTemporalLane.Decode(count, SqlVectorizedKind.Timestamp)).IsEqualTo((object)timestamp);
        }

        await Assert.That(SqlTemporalLane.Encode(DateTime.UnixEpoch.AddTicks(-1))).IsEqualTo(-1L);
    }

    /// <summary>Preserves extended finite dates and timestamps.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task ExtendedValues_RoundTripExactCounts()
    {
        foreach (var count in new long[] { int.MinValue + 1L, int.MaxValue - 1L })
        {
            var value = new SqlExtendedTemporal(count, SqlTemporalUnit.Date);
            await Assert.That(SqlTemporalLane.Encode(value)).IsEqualTo(count);
            await Assert.That(SqlTemporalLane.Decode(count, SqlVectorizedKind.Date)).IsEqualTo((object)value);
        }

        foreach (var count in new long[] { long.MinValue + 1, long.MaxValue - 1 })
        {
            var value = new SqlExtendedTemporal(count, SqlTemporalUnit.Microsecond);
            await Assert.That(SqlTemporalLane.Encode(value)).IsEqualTo(count);
            await Assert.That(SqlTemporalLane.Decode(count, SqlVectorizedKind.Timestamp)).IsEqualTo((object)value);
        }
    }

    /// <summary>Preserves each temporal type's signed infinity markers.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task Infinities_RoundTripBothTemporalKinds()
    {
        foreach (var kind in new[] { SqlVectorizedKind.Date, SqlVectorizedKind.Timestamp })
        {
            foreach (var count in new[] { long.MinValue, long.MaxValue })
            {
                var value = new SqlExtendedTemporal(count, kind == SqlVectorizedKind.Date ? SqlTemporalUnit.Date : SqlTemporalUnit.Microsecond);
                await Assert.That(SqlTemporalLane.Encode(value)).IsEqualTo(count);
                await Assert.That(SqlTemporalLane.Decode(count, kind)).IsEqualTo((object)value);
            }
        }
    }

    /// <summary>Rejects accidental attempts to treat ordinary numeric values as calendar values.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsNumericInputs()
    {
        await Assert.That(static () => SqlTemporalLane.Encode(0L)).Throws<InvalidOperationException>();
        await Assert.That(static () => SqlTemporalLane.Decode(0, SqlVectorizedKind.Int64)).Throws<InvalidOperationException>();
    }

    /// <summary>Recognizes only the supported temporal lane kinds.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task IsTemporal_RecognizesOnlyDateAndTimestamp()
    {
        foreach (var kind in Enum.GetValues<SqlVectorizedKind>())
        {
            await Assert.That(SqlTemporalLane.IsTemporal(kind)).IsEqualTo(kind is SqlVectorizedKind.Date or SqlVectorizedKind.Timestamp);
        }
    }
}
