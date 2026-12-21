// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;

namespace ReactiveDB.Tests;

/// <summary>Tests decoding Arrow duration values.</summary>
public sealed class ArrowTemporalDurationTests
{
    /// <summary>Arrow duration type union value.</summary>
    private const byte Duration = 18;

    /// <summary>Decodes signed duration values in each supported unit into exact ticks.</summary>
    /// <param name="unit">The Arrow time unit.</param>
    /// <param name="value">The signed stored duration.</param>
    /// <param name="ticks">The expected number of ticks.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments((short)0, 2L, 20_000_000L)]
    [Arguments((short)0, -2L, -20_000_000L)]
    [Arguments((short)1, 123L, 1_230_000L)]
    [Arguments((short)1, -123L, -1_230_000L)]
    [Arguments((short)2, 123L, 1230L)]
    [Arguments((short)2, -123L, -1230L)]
    [Arguments((short)3, 12_300L, 123L)]
    [Arguments((short)3, -12_300L, -123L)]
    [Arguments((short)2, 922_337_203_685_477_580L, 9_223_372_036_854_775_800L)]
    [Arguments((short)2, -922_337_203_685_477_580L, -9_223_372_036_854_775_800L)]
    public async Task ReadDuration_ValidValues_ReturnsTimeSpan(short unit, long value, long ticks)
    {
        var result = await ArrowTemporalFixture.ReadAsync(Duration, unit, null, null, Encode(value));

        await Assert.That(result).IsEqualTo(TimeSpan.FromTicks(ticks));
    }

    /// <summary>Uses milliseconds when the duration unit is omitted from the schema.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ReadDuration_OmittedUnit_DefaultsToMilliseconds()
    {
        const long milliseconds = -123;
        var result = await ArrowTemporalFixture.ReadAsync(Duration, null, null, null, Encode(milliseconds));

        await Assert.That(result).IsEqualTo(TimeSpan.FromMilliseconds(milliseconds));
    }

    /// <summary>Rejects durations outside the TimeSpan range or between ticks.</summary>
    /// <param name="unit">The Arrow time unit.</param>
    /// <param name="value">The invalid stored duration.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments((short)0, long.MaxValue)]
    [Arguments((short)0, long.MinValue)]
    [Arguments((short)1, long.MaxValue)]
    [Arguments((short)1, long.MinValue)]
    [Arguments((short)2, 922_337_203_685_477_581L)]
    [Arguments((short)2, -922_337_203_685_477_581L)]
    [Arguments((short)3, 1L)]
    [Arguments((short)3, -1L)]
    [Arguments((short)3, 101L)]
    [Arguments((short)3, -101L)]
    public async Task ReadDuration_InvalidRangeOrPrecision_ThrowsFormatException(short unit, long value) =>
        await Assert.That(async () => await ArrowTemporalFixture.ReadAsync(Duration, unit, null, null, Encode(value))).Throws<FormatException>();

    /// <summary>Encodes a signed duration using Arrow's little-endian representation.</summary>
    /// <param name="value">The stored duration.</param>
    /// <returns>The encoded duration.</returns>
    private static byte[] Encode(long value)
    {
        var data = new byte[sizeof(long)];
        BinaryPrimitives.WriteInt64LittleEndian(data, value);
        return data;
    }
}
