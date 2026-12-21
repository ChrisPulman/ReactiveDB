// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;

namespace ReactiveDB.Tests;

/// <summary>Checks decoding of Arrow time values from independent IPC bodies.</summary>
public sealed class ArrowTemporalTimeTests
{
    /// <summary>Time Bits.</summary>
    private const int TimeBits = 32;

    /// <summary>Wide Bits.</summary>
    private const int WideBits = 64;

    /// <summary>Sample millisecond count.</summary>
    private const int Milliseconds = 1234;

    /// <summary>Nanosecond unit tag.</summary>
    private const short Nanos = 3;

    /// <summary>Bits Per Byte.</summary>
    private const int BitsPerByte = 8;

    /// <summary>Time type tag.</summary>
    private const byte TimeType = 9;

    /// <summary>Reads time32 and time64 values in all supported units, including day boundaries.</summary>
    /// <param name="unit">Arrow time unit.</param>
    /// <param name="width">Physical bit width.</param>
    /// <param name="value">Raw value in the specified unit.</param>
    /// <param name="ticks">Expected ticks since midnight.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(0, 32, 0L, 0L)]
    [Arguments(0, 32, 86_399L, 863_990_000_000L)]
    [Arguments(1, 32, 0L, 0L)]
    [Arguments(1, 32, 86_399_999L, 863_999_990_000L)]
    [Arguments(2, 64, 0L, 0L)]
    [Arguments(2, 64, 86_399_999_999L, 863_999_999_990L)]
    [Arguments(3, 64, 0L, 0L)]
    [Arguments(3, 64, 86_399_999_999_900L, 863_999_999_999L)]
    public async Task ReadTime_ValidValues_ReturnsTimeOnly(int unit, int width, long value, long ticks)
    {
        var result = await ArrowTemporalFixture.ReadAsync(TimeType, (short)unit, width, null, Body(width, value));
        await Assert.That(result).IsEqualTo(new TimeOnly(ticks));
    }

    /// <summary>Uses milliseconds when the time unit is absent from the schema.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task ReadTime_OmittedUnit_UsesMilliseconds()
    {
        var result = await ArrowTemporalFixture.ReadAsync(TimeType, null, TimeBits, null, Body(TimeBits, Milliseconds));
        await Assert.That(result).IsEqualTo(TimeOnly.FromTimeSpan(TimeSpan.FromMilliseconds(Milliseconds)));
    }

    /// <summary>Rejects negative times and values at or beyond the next midnight.</summary>
    /// <param name="unit">Arrow time unit.</param>
    /// <param name="width">Physical bit width.</param>
    /// <param name="value">Raw value outside the time of day.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(0, 32, -1L)]
    [Arguments(0, 32, 86_400L)]
    [Arguments(1, 32, -1L)]
    [Arguments(1, 32, 86_400_000L)]
    [Arguments(2, 64, -1L)]
    [Arguments(2, 64, 86_400_000_000L)]
    [Arguments(3, 64, -100L)]
    [Arguments(3, 64, 86_400_000_000_000L)]
    [Arguments(3, 64, long.MaxValue)]
    public async Task ReadTime_OutOfRange_ThrowsFormatException(int unit, int width, long value) =>
        await Assert.That(async () => await ArrowTemporalFixture.ReadAsync(TimeType, (short)unit, width, null, Body(width, value))).Throws<FormatException>();

    /// <summary>Rejects nanoseconds that cannot be represented as whole ticks.</summary>
    /// <param name="value">Raw nanoseconds since midnight.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(1L)]
    [Arguments(101L)]
    [Arguments(86_399_999_999_999L)]
    public async Task ReadTime_SubTickNanoseconds_ThrowsFormatException(long value) =>
        await Assert.That(async () => await ArrowTemporalFixture.ReadAsync(TimeType, Nanos, WideBits, null, Body(WideBits, value))).Throws<FormatException>();

    /// <summary>Encodes a time value.</summary>
    /// <param name="width">Physical bit width.</param>
    /// <param name="value">Encoded units.</param>
    /// <returns>Value bytes.</returns>
    private static byte[] Body(int width, long value)
    {
        var data = new byte[width / BitsPerByte];
        if (width == TimeBits)
        {
            BinaryPrimitives.WriteInt32LittleEndian(data, checked((int)value));
        }
        else
        {
            BinaryPrimitives.WriteInt64LittleEndian(data, value);
        }

        return data;
    }
}
