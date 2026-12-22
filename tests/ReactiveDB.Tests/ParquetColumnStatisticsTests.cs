// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;

namespace ReactiveDB.Tests;

/// <summary>Stored Parquet column statistics contract tests.</summary>
public sealed class ParquetColumnStatisticsTests
{
    /// <summary>Fixture wire constant 2.</summary>
    private const int Wire2 = 2;

    /// <summary>Fixture wire constant 3.</summary>
    private const int Wire3 = 3;

    /// <summary>Fixture wire constant 4.</summary>
    private const int Wire4 = 4;

    /// <summary>Fixture wire constant 5.</summary>
    private const int Wire5 = 5;

    /// <summary>Fixture wire constant 6.</summary>
    private const int Wire6 = 6;

    /// <summary>Fixture wire constant 7.</summary>
    private const int Wire7 = 7;

    /// <summary>Fixture wire constant 8.</summary>
    private const int Wire8 = 8;

    /// <summary>Fixture wire constant 9.</summary>
    private const int Wire9 = 9;

    /// <summary>Column metadata index-page offset field, unrelated to statistics.</summary>
    private const int IndexPageOffsetField = 10;

    /// <summary>Fixture wire constant 12.</summary>
    private const int Wire12 = 12;

    /// <summary>Fixture wire constant 15.</summary>
    private const int Wire15 = 15;

    /// <summary>Fixture wire constant 31.</summary>
    private const int Wire31 = 31;

    /// <summary>Fixture wire constant 4L.</summary>
    private const long Wire4L = 4L;

    /// <summary>Fixture wire constant 63.</summary>
    private const int Wire63 = 63;

    /// <summary>Fixture wire constant 128.</summary>
    private const int Wire128 = 128;

    /// <summary>Fixture wire constant 127.</summary>
    private const int Wire127 = 127;

    /// <summary>Preserves missing values, zero counts, empty bounds and header booleans.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task StoredValues()
    {
        var fields = new Dictionary<int, object>
        {
            [1] = new byte[] { 1 },
            [Wire2] = new byte[] { 1 },
            [Wire3] = 0L,
            [Wire4] = 1L,
            [Wire5] = new byte[] { Wire2 },
            [Wire6] = Array.Empty<byte>(),
            [Wire7] = false,
            [Wire8] = true,
        };
        await using var stream = Fixture(fields);
        var columns = await Parquet.ReadColumnMetadataAsync(stream, default);
        var stats = columns[0].Statistics!;
        await Assert.That(stats.MinValue!.Count).IsEqualTo(0);
        await Assert.That(stats.MaxValue![0]).IsEqualTo((byte)Wire2);
        await Assert.That(stats.LegacyMin![0]).IsEqualTo((byte)1);
        await Assert.That(stats.LegacyMax![0]).IsEqualTo((byte)1);
        await Assert.That(stats.NullCount).IsEqualTo(0L);
        await Assert.That(stats.DistinctCount).IsEqualTo(1L);
        await Assert.That(stats.IsMinValueExact).IsTrue();
        await Assert.That(stats.IsMaxValueExact).IsFalse();
        await Assert.ThrowsAsync<NotSupportedException>(() => Task.Run(() => ((IList<byte>)stats.MaxValue)[0] = 0));
    }

    /// <summary>Uses per-bound legacy fallback and clones caller buffers.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FallbackAndOwnership()
    {
        byte[] bytes = [1];
        var stats = ParquetColumnStatistics.Parse(new() { [1] = bytes, [Wire2] = bytes }, 1);
        bytes[0] = 0;
        await Assert.That(stats.MinValue![0]).IsEqualTo((byte)1);
        await Assert.That(stats.MaxValue![0]).IsEqualTo((byte)1);
        await Assert.That(stats.NullCount).IsNull();
        await Assert.That(stats.DistinctCount).IsNull();
        await Assert.That(stats.IsMinValueExact).IsNull();
        await Assert.That(stats.IsMaxValueExact).IsNull();
        var empty = ParquetColumnStatistics.Parse([], 0);
        await Assert.That(empty.MinValue).IsNull();
        await Assert.That(empty.MaxValue).IsNull();
        await Assert.That(empty.LegacyMin).IsNull();
        await Assert.That(empty.LegacyMax).IsNull();
        var mixed = ParquetColumnStatistics.Parse(new() { [1] = bytes, [Wire6] = bytes }, 1);
        await Assert.That(mixed.MinValue![0]).IsEqualTo((byte)0);
        await Assert.That(mixed.MaxValue![0]).IsEqualTo((byte)0);
    }

    /// <summary>Rejects malformed known statistics fields.</summary>
    /// <param name="field">Known field identifier.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(1)]
    [Arguments(2)]
    [Arguments(3)]
    [Arguments(4)]
    [Arguments(5)]
    [Arguments(6)]
    [Arguments(7)]
    [Arguments(8)]
    public async Task InvalidTypes(int field)
    {
        await using var stream = Fixture(new() { [field] = new List<object>() });
        await Assert.ThrowsAsync<FormatException>(() => Parquet.ReadColumnMetadataAsync(stream, default));
    }

    /// <summary>Rejects negative and out-of-range counts and invalid integer wire types.</summary>
    /// <param name="count">Stored count.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(-1L)]
    [Arguments(2L)]
    public async Task InvalidCounts(long count)
    {
        await using var stream = Fixture(new() { [Wire3] = count });
        await Assert.ThrowsAsync<FormatException>(() => Parquet.ReadColumnMetadataAsync(stream, default));
    }

    /// <summary>Guards parser null input and distinguishes an absent statistics structure.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Missing()
    {
        await Assert.ThrowsAsync<ArgumentNullException>(static () => Task.Run(static () => ParquetColumnStatistics.Parse(null!, 0)));
        await using var stream = Fixture(null);
        var columns = await Parquet.ReadColumnMetadataAsync(stream, default);
        await Assert.That(columns[0].Statistics).IsNull();
        await using var emptyStream = Fixture([]);
        columns = await Parquet.ReadColumnMetadataAsync(emptyStream, default);
        await Assert.That(columns[0].Statistics).IsNotNull();
    }

    /// <summary>Column metadata field ten is an index-page offset, not statistics.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task IndexPageOffsetDoesNotReplaceStatistics()
    {
        await using var stream = Fixture(new() { [Wire3] = 1L });
        var columns = await Parquet.ReadColumnMetadataAsync(stream, default);
        await Assert.That(columns[0].Statistics!.NullCount).IsEqualTo((long?)1L);
    }

    /// <summary>Builds an independent compact footer with opaque page bytes.</summary>
    /// <param name="statistics">Optional statistics fields.</param>
    /// <returns>The fixture stream.</returns>
    private static MemoryStream Fixture(Dictionary<int, object>? statistics)
    {
        var detail = new Dictionary<int, object>
        {
            [Wire2] = new List<object> { 0 },
            [Wire3] = new List<object> { "x"u8.ToArray() },
            [Wire4] = 0,
            [Wire5] = 1L,
            [Wire6] = 1L,
            [Wire7] = 1L,
            [Wire9] = Wire4L,
            [IndexPageOffsetField] = Wire4L,
        };
        if (statistics is not null)
        {
            detail[Wire12] = statistics;
        }

        var chunk = new Dictionary<int, object> { [Wire3] = detail };
        var group = new Dictionary<int, object> { [1] = new List<object> { chunk }, [Wire3] = 1L };
        var metadata = new Dictionary<int, object> { [Wire3] = 1L, [Wire4] = new List<object> { group } };
        var stream = new MemoryStream();
        stream.Write("PAR1"u8);
        stream.Write(new byte[Wire4]);
        var start = stream.Position;
        Struct(stream, metadata);
        var length = new byte[sizeof(int)];
        BinaryPrimitives.WriteInt32LittleEndian(length, (int)(stream.Position - start));
        stream.Write(length);
        stream.Write("PAR1"u8);
        return stream;
    }

    /// <summary>Writes explicit compact field identifiers without delta headers.</summary>
    /// <param name="stream">The output buffer.</param>
    /// <param name="value">The structure fields.</param>
    private static void Struct(Stream stream, Dictionary<int, object> value)
    {
        foreach (var (key, item) in value)
        {
            stream.WriteByte(Type(item));
            Varint(stream, (ulong)key * Wire2);
            Value(stream, item);
        }

        stream.WriteByte(0);
    }

    /// <summary>Identifies the compact wire type of fixture values.</summary>
    /// <param name="value">A fixture value.</param>
    /// <returns>The compact wire type.</returns>
    private static byte Type(object value) => value switch
    {
        bool flag => flag ? (byte)1 : (byte)Wire2,
        int => Wire5,
        long => Wire6,
        byte[] => Wire8,
        List<object> => Wire9,
        _ => Wire12,
    };

    /// <summary>Writes a compact payload.</summary>
    /// <param name="stream">The output buffer.</param>
    /// <param name="value">The fixture value.</param>
    private static void Value(Stream stream, object value)
    {
        switch (value)
        {
            case bool:
                {
                    break;
                }

            case int number:
                {
                    Varint(stream, (ulong)((number << 1) ^ (number >> Wire31)));
                    break;
                }

            case long number:
                {
                    Varint(stream, (ulong)((number << 1) ^ (number >> Wire63)));
                    break;
                }

            case byte[] bytes:
                {
                    Varint(stream, (ulong)bytes.Length);
                    stream.Write(bytes);
                    break;
                }

            case List<object> list:
                {
                    stream.WriteByte((byte)((Math.Min(list.Count, Wire15) << Wire4) | (list.Count == 0 ? Wire12 : Type(list[0]))));
                    if (list.Count >= Wire15)
                    {
                        Varint(stream, (ulong)list.Count);
                    }

                    foreach (var item in list)
                    {
                        Value(stream, item);
                    }

                    break;
                }

            case Dictionary<int, object> fields:
                {
                    Struct(stream, fields);
                    break;
                }
        }
    }

    /// <summary>Writes an unsigned variable length integer.</summary>
    /// <param name="stream">The output buffer.</param>
    /// <param name="value">The integer.</param>
    private static void Varint(Stream stream, ulong value)
    {
        while (value >= Wire128)
        {
            stream.WriteByte((byte)((value & Wire127) | Wire128));
            value >>= Wire7;
        }

        stream.WriteByte((byte)value);
    }
}
