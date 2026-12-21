// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;

namespace ReactiveDB.Tests;

/// <summary>Verifies decoding of Arrow timestamp values.</summary>
public sealed class ArrowTemporalTimestampTests
{
    /// <summary>Arrow timestamp type tag.</summary>
    private const byte Timestamp = 10;

    /// <summary>Unzoned timestamps use an unspecified DateTime for each Arrow unit.</summary>
    /// <param name="unit">The Arrow time unit.</param>
    /// <param name="value">The encoded value.</param>
    /// <param name="ticks">The expected ticks relative to the Unix epoch.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments((short)0, 1L, 10_000_000L)]
    [Arguments((short)1, -1L, -10_000L)]
    [Arguments((short)2, 1L, 10L)]
    [Arguments((short)3, -100L, -1L)]
    public async Task ReadsUnzonedTimestamp(short unit, long value, long ticks)
    {
        var result = await ArrowTemporalFixture.ReadAsync(Timestamp, unit, null, null, Encode(value));
        var actual = await Assert.That(result).IsTypeOf<DateTime>();
        await Assert.That(actual).IsEqualTo(DateTime.UnixEpoch.AddTicks(ticks));
        await Assert.That(actual.Kind).IsEqualTo(DateTimeKind.Unspecified);
    }

    /// <summary>Zoned timestamps represent the instant in UTC for each Arrow unit.</summary>
    /// <param name="unit">The Arrow time unit.</param>
    /// <param name="value">The encoded value.</param>
    /// <param name="ticks">The expected ticks relative to the Unix epoch.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments((short)0, -1L, -10_000_000L)]
    [Arguments((short)1, 1L, 10_000L)]
    [Arguments((short)2, -1L, -10L)]
    [Arguments((short)3, 100L, 1L)]
    public async Task ReadsZonedTimestamp(short unit, long value, long ticks)
    {
        var result = await ArrowTemporalFixture.ReadAsync(Timestamp, unit, null, "America/New_York", Encode(value));
        var actual = await Assert.That(result).IsTypeOf<DateTimeOffset>();
        await Assert.That(actual).IsEqualTo(DateTimeOffset.UnixEpoch.AddTicks(ticks));
        await Assert.That(actual.Offset).IsEqualTo(TimeSpan.Zero);
    }

    /// <summary>Absent timestamp unit defaults to seconds and an empty zone is unzoned.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ReadsDefaultTimestampUnitAndEmptyZone()
    {
        var result = await ArrowTemporalFixture.ReadAsync(Timestamp, null, null, string.Empty, Encode(1));
        var actual = await Assert.That(result).IsTypeOf<DateTime>();
        await Assert.That(actual).IsEqualTo(DateTime.UnixEpoch.AddSeconds(1));
        await Assert.That(actual.Kind).IsEqualTo(DateTimeKind.Unspecified);
    }

    /// <summary>Rejects timestamp values that cannot be represented exactly or fit the date range.</summary>
    /// <param name="unit">The Arrow time unit.</param>
    /// <param name="value">The invalid encoded value.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments((short)0, 253_402_300_800L)]
    [Arguments((short)0, -62_135_596_801L)]
    [Arguments((short)0, long.MaxValue)]
    [Arguments((short)0, long.MinValue)]
    [Arguments((short)3, 1L)]
    [Arguments((short)3, -1L)]
    public async Task RejectsUnrepresentableTimestamp(short unit, long value) =>
        await Assert.That(async () => await ArrowTemporalFixture.ReadAsync(Timestamp, unit, null, null, Encode(value))).Throws<FormatException>();

    /// <summary>Encodes a timestamp as a little-endian signed 64-bit integer.</summary>
    /// <param name="value">The value to encode.</param>
    /// <returns>The encoded value.</returns>
    private static byte[] Encode(long value)
    {
        var bytes = new byte[sizeof(long)];
        BinaryPrimitives.WriteInt64LittleEndian(bytes, value);
        return bytes;
    }
}
