// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;

namespace ReactiveDB.Tests;

/// <summary>Stored Parquet column statistics contract tests.</summary>
public sealed class ParquetStatisticsSqlTests
{
    /// <summary>Metadata projection query.</summary>
    private const string MetadataSql = "SELECT * FROM parquet_metadata('input')";

    /// <summary>Decoded lower bound column.</summary>
    private const string MinimumValueColumn = "stats_min_value";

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

    /// <summary>Projects unknown and stored statistics independently of page decoding.</summary>
    /// <returns>The verification task.</returns>
    [Test]
    public async Task ProjectsStatistics()
    {
        await using var missing = Fixture(null);
        var absent = await missing.QueryParquetAsync(MetadataSql, default).SingleAsync();
        await Assert.That(absent["stats_null_count"]).IsNull();
        await Assert.That(absent["stats_min_raw"]).IsNull();
        await Assert.That(absent["min_is_exact"]).IsNull();
        string[] absentColumns =
        [
            "stats_distinct_count", "stats_min", "stats_max", MinimumValueColumn, "stats_max_value", "stats_max_raw", "stats_min_value_raw", "stats_max_value_raw", "max_is_exact",
        ];
        foreach (var name in absentColumns)
        {
            await Assert.That(absent[name]).IsNull();
        }

        await Assert.That(absent["column_id"]).IsEqualTo(0L);
        await Assert.That(absent["encodings"]).IsEqualTo("0");
        await using var stored = Fixture(new() { [Wire3] = 0L, [Wire4] = 1L, [Wire6] = Array.Empty<byte>(), [Wire8] = false });
        var row = await stored.QueryParquetAsync(MetadataSql, default).SingleAsync();
        await Assert.That(row["stats_null_count"]).IsEqualTo(0L);
        await Assert.That(row["stats_distinct_count"]).IsEqualTo(1L);
        await Assert.That(row["stats_min_value_raw"]).IsNotNull();
        await Assert.That((bool)row["min_is_exact"]!).IsFalse();
        await Assert.That(row[MinimumValueColumn]).IsNull();
    }

    /// <summary>Uses declared physical types and keeps malformed bounds raw.</summary>
    /// <returns>The verification task.</returns>
    [Test]
    public async Task DecodesBounds()
    {
        var field = new Dictionary<int, object> { [1] = 1, [Wire4] = "x"u8.ToArray() };
        var bytes = new byte[sizeof(int)];
        BinaryPrimitives.WriteInt32LittleEndian(bytes, Wire7);
        await using var stream = Fixture(new() { [1] = bytes, [Wire2] = bytes, [Wire5] = bytes, [Wire6] = bytes }, field);
        var row = await stream.QueryParquetAsync(MetadataSql, default).SingleAsync();
        await Assert.That(row["stats_min"]).IsEqualTo(Wire7);
        await Assert.That(row["stats_max"]).IsEqualTo(Wire7);
        await Assert.That(row[MinimumValueColumn]).IsEqualTo(Wire7);
        await Assert.That(row["stats_max_value"]).IsEqualTo(Wire7);
        await using var invalid = Fixture(new() { [Wire6] = Array.Empty<byte>() }, field);
        var bad = await invalid.QueryParquetAsync(MetadataSql, default).SingleAsync();
        await Assert.That(bad[MinimumValueColumn]).IsNull();
        field[Wire4] = "other"u8.ToArray();
        await using var unmatched = Fixture(new() { [Wire6] = bytes }, field);
        var unknown = await unmatched.QueryParquetAsync(MetadataSql, default).SingleAsync();
        await Assert.That(unknown[MinimumValueColumn]).IsNull();
    }

    /// <summary>Decodes typed binary values and handles missing and invalid annotations.</summary>
    /// <returns>The verification task.</returns>
    [Test]
    public async Task BinaryBounds()
    {
        var field = new Dictionary<int, object> { [1] = Wire6, [Wire4] = "x"u8.ToArray(), [Wire6] = 0 };
        await using var text = Fixture(new() { [Wire6] = "hello"u8.ToArray() }, field);
        var row = await text.QueryParquetAsync(MetadataSql, default).SingleAsync();
        await Assert.That(row[MinimumValueColumn]).IsEqualTo("hello");
        await using var invalidText = Fixture(new() { [Wire6] = new byte[] { byte.MaxValue } }, field);
        var invalid = await invalidText.QueryParquetAsync(MetadataSql, default).SingleAsync();
        await Assert.That(invalid[MinimumValueColumn]).IsNull();
        field[1] = Wire7;
        _ = field.Remove(Wire6);
        field[Wire2] = 1;
        await using var fixedBytes = Fixture(new() { [Wire6] = new byte[] { 1 } }, field);
        var fixedRow = await fixedBytes.QueryParquetAsync(MetadataSql, default).SingleAsync();
        await Assert.That(fixedRow[MinimumValueColumn]).IsNotNull();
        _ = field.Remove(Wire2);
        await using var unsized = Fixture(new() { [Wire6] = new byte[] { 1 } }, field);
        var unsizedRow = await unsized.QueryParquetAsync(MetadataSql, default).SingleAsync();
        await Assert.That(unsizedRow[MinimumValueColumn]).IsNull();
        field[Wire2] = (long)int.MaxValue + 1;
        await using var oversized = Fixture(new() { [Wire6] = new byte[] { 1 } }, field);
        var oversizedRow = await oversized.QueryParquetAsync(MetadataSql, default).SingleAsync();
        await Assert.That(oversizedRow[MinimumValueColumn]).IsNull();
    }

    /// <summary>Rejects invalid Boolean bounds while preserving raw bytes.</summary>
    /// <param name="length">Encoded length.</param>
    /// <param name="value">Encoded value.</param>
    /// <returns>The verification task.</returns>
    [Test]
    [Arguments(0, 0)]
    [Arguments(1, 0)]
    [Arguments(1, 1)]
    [Arguments(1, 2)]
    public async Task BooleanBounds(int length, int value)
    {
        var bytes = new byte[length];
        if (length > 0)
        {
            bytes[0] = (byte)value;
        }

        var field = new Dictionary<int, object> { [1] = 0, [Wire4] = "x"u8.ToArray() };
        await using var stream = Fixture(new() { [Wire6] = bytes }, field);
        var row = await stream.QueryParquetAsync(MetadataSql, default).SingleAsync();
        await Assert.That(row[MinimumValueColumn]).IsEqualTo(length == 1 && value < Wire2 ? (object)(value == 1) : null);
    }

    /// <summary>Creates a file whose only column has a binary or text minimum.</summary>
    /// <param name="minimum">Stored bound.</param>
    /// <param name="text">Whether the column is annotated as text.</param>
    /// <returns>File content.</returns>
    internal static byte[] BinaryBounds(byte[] minimum, bool text)
    {
        var field = new Dictionary<int, object> { [1] = Wire6, [Wire4] = "x"u8.ToArray() };
        if (text)
        {
            field[Wire6] = 0;
        }

        using var stream = Fixture(new() { [Wire6] = minimum }, field);
        return stream.ToArray();
    }

    /// <summary>Builds an independent compact footer with opaque page bytes.</summary>
    /// <param name="statistics">Optional statistics fields.</param>
    /// <param name="field">Optional schema field.</param>
    /// <returns>The fixture stream.</returns>
    private static MemoryStream Fixture(Dictionary<int, object>? statistics, Dictionary<int, object>? field = null)
    {
        var detail = new Dictionary<int, object>
        {
            [1] = 1,
            [Wire2] = new List<object> { 0 },
            [Wire3] = new List<object> { "x"u8.ToArray() },
            [Wire4] = 0,
            [Wire5] = 1L,
            [Wire6] = 1L,
            [Wire7] = 1L,
            [Wire9] = Wire4L,
        };
        if (statistics is not null)
        {
            detail[Wire12] = statistics;
        }

        var chunk = new Dictionary<int, object> { [Wire3] = detail };
        var group = new Dictionary<int, object> { [1] = new List<object> { chunk }, [Wire3] = 1L };
        var metadata = new Dictionary<int, object> { [Wire3] = 1L, [Wire4] = new List<object> { group } };
        if (field is not null)
        {
            detail[1] = field[1];
            metadata[Wire2] = new List<object> { field };
        }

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
