// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Materializes independently encoded nested files through the public reader.</summary>
public sealed class ParquetNestedQueryTests
{
    /// <summary>Compact fixture constant.</summary>
    private const int Wire12 = 12;

    /// <summary>Compact fixture constant.</summary>
    private const int Wire127 = 127;

    /// <summary>Compact fixture constant.</summary>
    private const int Wire128 = 128;

    /// <summary>Compact fixture constant.</summary>
    private const int Wire15 = 15;

    /// <summary>Compact fixture constant.</summary>
    private const int Wire2 = 2;

    /// <summary>Compact fixture constant.</summary>
    private const int Wire31 = 31;

    /// <summary>Compact fixture constant.</summary>
    private const int Wire4 = 4;

    /// <summary>Compact fixture constant.</summary>
    private const int Wire5 = 5;

    /// <summary>Compact fixture constant.</summary>
    private const int Wire6 = 6;

    /// <summary>Compact fixture constant.</summary>
    private const int Wire63 = 63;

    /// <summary>Compact fixture constant.</summary>
    private const int Wire7 = 7;

    /// <summary>Compact fixture constant.</summary>
    private const int Wire8 = 8;

    /// <summary>Compact fixture constant.</summary>
    private const int Wire9 = 9;

    /// <summary>Both stream functions bind top-level nested values.</summary>
    /// <param name="function">The input function.</param>
    /// <returns>The verification task.</returns>
    [Test]
    [Arguments("read_parquet")]
    [Arguments("parquet_scan")]
    public async Task QueriesNestedRows(string function)
    {
        await using var stream = Fixture(0);
        var count = 0;
        await foreach (var row in Parquet.QueryParquetAsync(stream, $"SELECT g FROM {function}('input') WHERE g IS NOT NULL", default))
        {
            const int expected = 42;
            var nested = (IReadOnlyDictionary<string, object?>)row["g"]!;
            await Assert.That(nested["x"]).IsEqualTo(expected);
            await Assert.That(row.Count).IsEqualTo(1);
            count++;
        }

        await Assert.That(count).IsEqualTo(1);
    }

    /// <summary>Physical descendants cannot bind as independent SQL columns.</summary>
    /// <returns>The verification task.</returns>
    [Test]
    public async Task RejectsDescendantBinding()
    {
        await using var stream = Fixture(0);
        await Assert.That(async () =>
        {
            await foreach (var row in Parquet.QueryParquetAsync(stream, "SELECT x FROM read_parquet('input')", default))
            {
                _ = row;
            }
        }).Throws<ArgumentException>();
    }

    /// <summary>Counts materialized nested rows.</summary>
    /// <returns>The verification task.</returns>
    [Test]
    public async Task CountsNestedRows()
    {
        await using var stream = Fixture(0);
        var count = 0;
        await foreach (var row in Parquet.QueryParquetAsync(stream, "SELECT COUNT(*) AS n FROM read_parquet('input')", default))
        {
            await Assert.That(Convert.ToInt64(row["n"], System.Globalization.CultureInfo.InvariantCulture)).IsEqualTo(1L);
            count++;
        }

        await Assert.That(count).IsEqualTo(1);
    }

    /// <summary>Empty nested inputs retain named bindings.</summary>
    /// <returns>The verification task.</returns>
    [Test]
    public async Task QueriesEmptyNestedSchema()
    {
        await using var stream = Fixture(0, true);
        var count = 0;
        await foreach (var row in Parquet.QueryParquetAsync(stream, "SELECT g FROM parquet_scan('input')", default))
        {
            count++;
        }

        await Assert.That(count).IsEqualTo(0);
    }

    /// <summary>Builds a nested required integer fixture.</summary>
    /// <param name="mode">Required, repeated struct or list encoding.</param>
    /// <param name="empty">Whether to omit row groups.</param>
    /// <returns>The complete caller-owned file.</returns>
    private static MemoryStream Fixture(int mode, bool empty = false)
    {
        const int two = 2;
        var repeated = mode != 0;
        var page = Convert.FromHexString(repeated ? "1500152215222C15041500150615060000020000000302030000000306002A000000" : "1500150815082C150215001506150600002A000000");
        const int start = 4;
        var root = new Dictionary<int, object> { [4] = "r"u8.ToArray(), [5] = 1 };
        var nested = new Dictionary<int, object> { [3] = repeated ? two : 0, [4] = "g"u8.ToArray(), [5] = 1 };
        var field = new Dictionary<int, object> { [1] = 1, [3] = repeated ? 1 : 0, [4] = "x"u8.ToArray() };
        var detail = new Dictionary<int, object> { [1] = 1, [3] = new List<object> { "g"u8.ToArray(), "x"u8.ToArray() }, [4] = 0, [5] = repeated ? two : 1, [7] = page.Length, [9] = start };
        var chunk = new Dictionary<int, object> { [3] = detail };
        var group = new Dictionary<int, object> { [1] = new List<object> { chunk }, [3] = 1L };
        var metadata = new Dictionary<int, object> { [2] = new List<object> { root, nested, field }, [3] = 1L, [4] = new List<object> { group } };
        if (mode == two)
        {
            const int listType = 3;
            nested[3] = 0;
            nested[6] = listType;
            var wrapper = new Dictionary<int, object> { [3] = two, [4] = "list"u8.ToArray(), [5] = 1 };
            metadata[2] = new List<object> { root, nested, wrapper, field };
            detail[3] = new List<object> { "g"u8.ToArray(), "list"u8.ToArray(), "x"u8.ToArray() };
        }

        if (empty)
        {
            metadata[3] = 0L;
            metadata[4] = new List<object>();
        }

        var stream = new MemoryStream();
        stream.Write("PAR1"u8);
        stream.Write(page);
        var footerStart = stream.Position;
        Struct(stream, metadata);
        var size = new byte[sizeof(int)];
        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(size, (int)(stream.Position - footerStart));
        stream.Write(size);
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
