// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares exact-statistics pruning with residual-only scanning.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Comparison operator = {Operation}")]
public class ParquetPruningBenchmarks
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

    /// <summary>Fixture wire constant 10.</summary>
    private const int Wire10 = 10;

    /// <summary>Fixture wire constant 12.</summary>
    private const int Wire12 = 12;

    /// <summary>Fixture wire constant 15.</summary>
    private const int Wire15 = 15;

    /// <summary>Fixture wire constant 31.</summary>
    private const int Wire31 = 31;

    /// <summary>Fixture wire constant 63.</summary>
    private const int Wire63 = 63;

    /// <summary>Fixture wire constant 128.</summary>
    private const int Wire128 = 128;

    /// <summary>Fixture wire constant 127.</summary>
    private const int Wire127 = 127;

    /// <summary>Fixture equality operand.</summary>
    private const int Wire42 = 42;

    /// <summary>Gets or sets the range or inequality token.</summary>
    [Params("<", "<=", ">", ">=", "!=", "<>")]
    public string Operation { get; set; } = ">";

    /// <summary>Scans both independent groups.</summary>
    /// <returns>Materialized checksum.</returns>
    [Benchmark(Baseline = true)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task<int> Scan() => Execute("SELECT x FROM read_parquet('input') WHERE (x = 42)");

    /// <summary>Skips the excluded group's page.</summary>
    /// <returns>Materialized checksum.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task<int> Prune() => Execute("SELECT x FROM read_parquet('input') WHERE x = 42");

    /// <summary>Scans both groups for a range or inequality.</summary>
    /// <returns>Materialized checksum.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task<int> ComparisonScan() => Execute($"SELECT x FROM read_parquet('input') WHERE (x {Operation} 42)");

    /// <summary>Eliminates groups using comparison bounds.</summary>
    /// <returns>Materialized checksum.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task<int> ComparisonPrune() => Execute($"SELECT x FROM read_parquet('input') WHERE x {Operation} 42");

    /// <summary>Enumerates the query result.</summary>
    /// <param name="sql">Query.</param>
    /// <returns>Checksum.</returns>
    private static async Task<int> Execute(string sql)
    {
        await using var stream = Fixture();
        var sum = 0;
        await foreach (var row in stream.QueryParquetAsync(sql, CancellationToken.None))
        {
            sum += (int)row["x"]!;
        }

        return sum;
    }

    /// <summary>Creates two independent required integer pages and exact footer bounds.</summary>
    /// <param name="exact">Whether bounds are exact.</param>
    /// <returns>Seekable file.</returns>
    private static MemoryStream Fixture(bool exact = true)
    {
        var stream = new MemoryStream();
        stream.Write("PAR1"u8);
        var groups = new List<object>();
        foreach (var number in new[] { 1, Wire42 })
        {
            var page = Convert.FromHexString("1500150815082C150215001506150600002A000000");
            BinaryPrimitives.WriteInt32LittleEndian(page.AsSpan(page.Length - sizeof(int)), number);
            var offset = stream.Position;
            stream.Write(page);
            var bytes = new byte[sizeof(int)];
            BinaryPrimitives.WriteInt32LittleEndian(bytes, number);
            var stats = new Dictionary<int, object> { [Wire5] = bytes, [Wire6] = bytes, [Wire7] = exact, [Wire8] = exact };
            var detail = new Dictionary<int, object>
            {
                [1] = 1, [Wire3] = new List<object> { "x"u8.ToArray() }, [Wire4] = 0,
                [Wire5] = 1L, [Wire7] = (long)page.Length, [Wire9] = offset, [Wire10] = stats,
            };
            groups.Add(new Dictionary<int, object> { [1] = new List<object> { new Dictionary<int, object> { [Wire3] = detail } }, [Wire3] = 1L });
        }

        var field = new Dictionary<int, object> { [1] = 1, [Wire3] = 0, [Wire4] = "x"u8.ToArray() };
        var metadata = new Dictionary<int, object>
        {
            [Wire2] = new List<object> { new Dictionary<int, object> { [Wire5] = 1 }, field },
            [Wire3] = (long)Wire2, [Wire4] = groups,
            [Wire7] = new List<object> { new Dictionary<int, object> { [1] = new Dictionary<int, object>() } },
        };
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
