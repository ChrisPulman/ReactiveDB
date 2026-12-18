// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;

namespace ReactiveDB.Tests;

/// <summary>Verifies legacy timestamp precision and hostile payloads.</summary>
public sealed class ParquetInt96Tests
{
    /// <summary>Physical timestamp type.</summary>
    private const string TimestampType = "INT96";

    /// <summary>Truncated payload size.</summary>
    private const int TruncatedWidth = 11;

    /// <summary>Trailing payload size.</summary>
    private const int TrailingWidth = 13;

    /// <summary>Checks Julian date bounds, epoch conversion and sub-tick truncation.</summary>
    /// <param name="day">Julian day.</param>
    /// <param name="nanos">Nanoseconds within the day.</param>
    /// <param name="ticks">Expected Gregorian ticks.</param>
    /// <returns>The assertion task.</returns>
    [Test]
    [Arguments(1_721_426U, 0UL, 0L)]
    [Arguments(2_440_588U, 0UL, 621_355_968_000_000_000L)]
    [Arguments(2_440_587U, 86_399_999_999_999UL, 621_355_967_999_999_999L)]
    [Arguments(2_440_588U, 199UL, 621_355_968_000_000_001L)]
    [Arguments(5_373_484U, 86_399_999_999_999UL, 3_155_378_975_999_999_999L)]
    public async Task Timestamps(uint day, ulong nanos, long ticks)
    {
        var value = (DateTime)ParquetPlain.Decode(TimestampType, Payload(day, nanos), 1)[0];
        await Assert.That(value.Ticks).IsEqualTo(ticks);
        await Assert.That(value.Kind).IsEqualTo(DateTimeKind.Unspecified);
    }

    /// <summary>Rejects out-of-range day and time components.</summary>
    /// <param name="day">Julian day.</param>
    /// <param name="nanos">Nanoseconds within the day.</param>
    /// <returns>The assertion task.</returns>
    [Test]
    [Arguments(uint.MaxValue, 0UL)]
    [Arguments(2_440_588U, 86_400_000_000_000UL)]
    [Arguments(2_440_588U, ulong.MaxValue)]
    public async Task InvalidComponents(uint day, ulong nanos) =>
        await Assert.That(() => ParquetPlain.Decode(TimestampType, Payload(day, nanos), 1)).Throws<FormatException>();

    /// <summary>Checks framing, null and invalid arguments.</summary>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task InvalidFraming()
    {
        await Assert.That(static () => ParquetPlain.Decode(TimestampType, new byte[TruncatedWidth], 1)).Throws<FormatException>();
        await Assert.That(static () => ParquetPlain.Decode(TimestampType, new byte[TrailingWidth], 1)).Throws<FormatException>();
        await Assert.That(static () => ParquetPlain.Decode(TimestampType, null!, 1)).Throws<ArgumentNullException>();
        await Assert.That(static () => ParquetPlain.Decode(TimestampType, [], -1)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(ParquetPlain.Decode(TimestampType, [], 0).Length).IsEqualTo(0);
        await Assert.That(static () => ParquetPlain.Encode(TimestampType, [])).Throws<ArgumentException>();
    }

    /// <summary>Reads both plain values and plain dictionary entries.</summary>
    /// <param name="hex">Framed page bytes.</param>
    /// <returns>The assertion task.</returns>
    [Test]
    [Arguments("1500151815182C1502150015061506000000000000000000008C3D2500")]
    [Arguments("1504151815184C15021500000000000000000000008C3D25001500150615062C15021510150615060000010200")]
    public async Task Pages(string hex)
    {
        var values = ParquetPages.Decode(Convert.FromHexString(hex), TimestampType, 0, false, 0, 1, default);
        await Assert.That(values[0]).IsEqualTo(DateTime.SpecifyKind(DateTime.UnixEpoch, DateTimeKind.Unspecified));
    }

    /// <summary>Preserves exact epoch nanoseconds beyond the CLR calendar.</summary>
    /// <param name="day">The Julian day.</param>
    /// <returns>The assertion task.</returns>
    [Test]
    [Arguments(0U)]
    [Arguments(1_721_425U)]
    [Arguments(5_373_485U)]
    [Arguments(2_147_483_647U)]
    public async Task ExtendedDays(uint day)
    {
        const ulong nanos = 199;
        const long nanosPerDay = 86_400_000_000_000;
        const int epochDay = 2_440_588;
        var value = (NanosecondTimestamp)ParquetPlain.Decode(TimestampType, Payload(day, nanos), 1)[0];
        await Assert.That(value.NanosecondsSinceUnixEpoch).IsEqualTo((((Int128)day - epochDay) * nanosPerDay) + nanos);
        await Assert.That(value.IsAdjustedToUtc).IsFalse();
    }

    /// <summary>Checks canonical overflow recovery and malformed representations.</summary>
    /// <param name="day">Signed encoded day.</param>
    /// <param name="nanos">Signed encoded nanoseconds.</param>
    /// <param name="valid">Whether recovery is canonical.</param>
    /// <returns>The assertion task.</returns>
    [Test]
    [Arguments(-105_862_232, -32_509_551_616_000L, true)]
    [Arguments(-105_862_232, 1L, false)]
    [Arguments(-105_862_232, -86_400_000_000_000L, false)]
    [Arguments(-105_862_232, -1L, false)]
    [Arguments(-1, 0L, false)]
    [Arguments(int.MinValue, 0L, false)]
    [Arguments(-106_751_991, 0L, true)]
    [Arguments(-106_751_992, 0L, false)]
    public async Task OverflowComponents(int day, long nanos, bool valid)
    {
        const int epochDay = 2_440_588;
        const long microsPerDay = 86_400_000_000;
        const int longBits = 64;
        const int nanosPerMicro = 1000;
        const int width = 12;
        const int dayOffset = 8;
        var bytes = new byte[width];
        BinaryPrimitives.WriteInt64LittleEndian(bytes, nanos);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(dayOffset), day);
        if (valid)
        {
            var value = (NanosecondTimestamp)ParquetPlain.Decode(TimestampType, bytes, 1)[0];
            var expectedMicros = (((Int128)day - epochDay) * microsPerDay) + (nanos / nanosPerMicro) + (Int128.One << longBits);
            await Assert.That(value.NanosecondsSinceUnixEpoch).IsEqualTo(expectedMicros * nanosPerMicro);
            await Assert.That(value.IsAdjustedToUtc).IsFalse();
        }
        else
        {
            await Assert.That(() => ParquetPlain.Decode(TimestampType, bytes, 1)).Throws<FormatException>();
        }
    }

    /// <summary>Creates an independent little-endian timestamp fixture.</summary>
    /// <param name="day">Julian day.</param>
    /// <param name="nanos">Nanoseconds within the day.</param>
    /// <returns>The encoded bytes.</returns>
    private static byte[] Payload(uint day, ulong nanos)
    {
        const int width = 12;
        const int dayOffset = 8;
        var bytes = new byte[width];
        BinaryPrimitives.WriteUInt64LittleEndian(bytes, nanos);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(dayOffset), day);
        return bytes;
    }
}
