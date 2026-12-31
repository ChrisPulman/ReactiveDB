// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;

namespace ReactiveDB.Tests;

/// <summary>Independent group pruning fixtures.</summary>
public sealed partial class ParquetPruningTests
{
    /// <summary>Signed integer width.</summary>
    private const int Wire32 = 32;

    /// <summary>Signed integer annotation identifier.</summary>
    private const int Wire17 = 17;

    /// <summary>Simple equality query.</summary>
    private const string EqualityQuery = "SELECT x FROM read_parquet('input') WHERE x = 42";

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

    /// <summary>Compares optimized SQL with explicit full scanning.</summary>
    /// <returns>Verification task.</returns>
    [Test]
    public async Task SkipsOnlyExcludedData()
    {
        await using var stream = Fixture();
        var selected = new List<object?>();
        await foreach (var row in stream.QueryParquetAsync(EqualityQuery, default))
        {
            selected.Add(row["x"]);
        }

        await Assert.That(selected.Count).IsEqualTo(1);
        await Assert.That(selected[0]).IsEqualTo(Wire42);
        var optimizedBytes = stream.ReadBytes;
        selected.Clear();
        await foreach (var row in stream.QueryParquetAsync(EqualityQuery, null, new ParquetScanOptions { EnableRowGroupPruning = false }, default))
        {
            selected.Add(row["x"]);
        }

        await Assert.That(selected.Count).IsEqualTo(1);
        await Assert.That(stream.ReadBytes - optimizedBytes).IsGreaterThan(optimizedBytes);
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        await Assert.ThrowsAsync<OperationCanceledException>(async () =>
        {
            await foreach (var row in stream.QueryParquetAsync(EqualityQuery, cancellation.Token))
            {
                selected.Add(row["x"]);
            }
        });
    }

    /// <summary>Unsupported SQL forms preserve matching and empty results.</summary>
    /// <returns>Verification task.</returns>
    [Test]
    public async Task PreservesResidualForms()
    {
        await using var stream = Fixture();
        foreach (var predicate in new[] { "x = 42 OR x = 1", "x >= 1", "x = 42 AND x > 0", "x IN (1, 42)" })
        {
            var count = 0;
            await foreach (var row in stream.QueryParquetAsync($"SELECT x FROM read_parquet('input') WHERE {predicate}", default))
            {
                count += row.Count;
            }

            await Assert.That(count).IsGreaterThan(0);
        }

        var missing = 0;
        await foreach (var row in stream.QueryParquetAsync("SELECT x FROM read_parquet('input') WHERE x = -1", default))
        {
            missing += row.Count;
        }

        await Assert.That(missing).IsEqualTo(0);
    }

    /// <summary>Malformed statistics fail open without excluding matching rows.</summary>
    /// <returns>Verification task.</returns>
    [Test]
    public async Task FallsBackForMalformedStatistics()
    {
        for (var scenario = 1; scenario <= Wire5; scenario++)
        {
            await using var stream = Fixture(true, scenario);
            var count = 0;
            await foreach (var row in stream.QueryParquetAsync(EqualityQuery, default))
            {
                count += row.Count;
            }

            await Assert.That(count).IsEqualTo(1);
        }
    }

    /// <summary>Missing or inexact bounds retain residual filtering.</summary>
    /// <returns>Verification task.</returns>
    [Test]
    public async Task FallsBackForInexactStatistics()
    {
        await using var stream = Fixture(false);
        var count = 0;
        await foreach (var row in stream.QueryParquetAsync(EqualityQuery, default))
        {
            count += row.Count;
        }

        await Assert.That(count).IsEqualTo(1);
    }

    /// <summary>Ignores misplaced statistics instead of excluding either data page.</summary>
    /// <returns>Verification task.</returns>
    [Test]
    public async Task IgnoresStatisticsAtIndexOffsetField()
    {
        await using var stream = Fixture(mutate: static metadata =>
        {
            foreach (var item in (List<object>)metadata[Wire4])
            {
                var chunk = (Dictionary<int, object>)((List<object>)((Dictionary<int, object>)item)[1])[0];
                var detail = (Dictionary<int, object>)chunk[Wire3];
                detail[Wire10] = detail[Wire12];
                _ = detail.Remove(Wire12);
            }
        });
        await Assert.That(await CountQuery(stream, EqualityQuery)).IsEqualTo(1);
        var enabledBytes = stream.ReadBytes;
        await Assert.That(await CountQuery(stream, EqualityQuery, false)).IsEqualTo(1);
        await Assert.That(stream.ReadBytes - enabledBytes).IsEqualTo(enabledBytes);
    }

    /// <summary>Exercises fail-open metadata guards through the public SQL reader.</summary>
    /// <returns>Verification task.</returns>
    [Test]
    public async Task ChecksMetadataGuards()
    {
        Action<Dictionary<int, object>>[] mutations =
        [
            static m => { _ = m.Remove(Wire7); },
            static m => m[Wire7] = new List<object>(),
            static m => m[Wire7] = new List<object> { 0 },
            static m => m[Wire7] = new List<object> { new Dictionary<int, object>() },
            static m => m[Wire7] = new List<object> { new Dictionary<int, object> { [1] = 0 } },
            static m => Field(m)[Wire6] = Wire17,
            static m => Field(m)[Wire10] = new Dictionary<int, object> { [Wire10] = new Dictionary<int, object> { [1] = Wire32, [Wire2] = true } },
            static m => Detail(m)[1] = 1L,
            static m => ((Dictionary<int, object>)Detail(m)[Wire12])[Wire6] = Array.Empty<byte>(),
            static m => ((Dictionary<int, object>)Detail(m)[Wire12])[Wire7] = 0,
            static m => ((Dictionary<int, object>)Detail(m)[Wire12])[Wire8] = 0,
            static m => ((Dictionary<int, object>)Detail(m)[Wire12])[Wire7] = false,
            static m => ((Dictionary<int, object>)Detail(m)[Wire12])[Wire8] = false,
            static m => Detail(m)[Wire12] = new Dictionary<int, object>(),
            static m => Detail(m)[Wire12] = 0,
            static m => Detail(m)[Wire12] = new Dictionary<int, object> { [Wire7] = true, [Wire8] = true },
        ];
        foreach (var mutation in mutations)
        {
            await using var stream = Fixture(mutate: mutation);
            await Assert.That(await CountQuery(stream, EqualityQuery)).IsEqualTo(1);
        }
    }

    /// <summary>Malformed schema fields fail before row group elimination.</summary>
    /// <returns>The verification task.</returns>
    [Test]
    public async Task RejectsMalformedPruningSchema()
    {
        Action<Dictionary<int, object>>[] mutations =
        [
            static m => Field(m)[Wire3] = -1,
            static m => Field(m)[Wire3] = Wire3,
            static m => Field(m)[Wire5] = -1,
            static m => Field(m)[Wire5] = 1,
        ];
        foreach (var mutation in mutations)
        {
            await using var stream = Fixture(mutate: mutation);
            await Assert.That(async () => await CountQuery(stream, EqualityQuery)).Throws<FormatException>();
        }
    }

    /// <summary>Malformed chunk metadata cannot cause false exclusion.</summary>
    /// <returns>Verification task.</returns>
    [Test]
    public async Task RejectsInvalidChunks()
    {
        Action<Dictionary<int, object>>[] mutations =
        [
            static m => Detail(m)[1] = Wire2,
            static m => Detail(m)[Wire3] = new List<object>(),
            static m => Detail(m)[Wire3] = new List<object> { 0 },
            static m => Detail(m)[Wire3] = new List<object> { "y"u8.ToArray() },
            static m => Chunk(m)[1] = "external"u8.ToArray(),
            static m => Chunk(m)[Wire3] = 0,
            static m => ((List<object>)((Dictionary<int, object>)((List<object>)m[Wire4])[0])[1])[0] = 0,
            static m => Field(m)[1] = Wire3,
            static m => Field(m)[Wire3] = Wire2,
            static m => Field(m)[Wire5] = 1,
        ];
        foreach (var mutation in mutations)
        {
            await using var stream = Fixture(mutate: mutation);
            await Assert.ThrowsAsync<FormatException>(() => CountQuery(stream, EqualityQuery));
        }
    }

    /// <summary>Prunes native signed 64-bit bounds without narrowing.</summary>
    /// <returns>Verification task.</returns>
    [Test]
    public async Task PrunesWideIntegers()
    {
        await using var stream = Fixture(mutate: static metadata =>
        {
            Field(metadata)[1] = Wire2;
            foreach (var item in (List<object>)metadata[Wire4])
            {
                var chunk = (Dictionary<int, object>)((List<object>)((Dictionary<int, object>)item)[1])[0];
                var detail = (Dictionary<int, object>)chunk[Wire3];
                detail[1] = Wire2;
                var bytes = new byte[sizeof(long)];
                BinaryPrimitives.WriteInt64LittleEndian(bytes, 1);
                detail[Wire12] = new Dictionary<int, object> { [Wire5] = bytes, [Wire6] = bytes, [Wire7] = true, [Wire8] = true };
            }
        });
        await Assert.That(await CountQuery(stream, EqualityQuery)).IsEqualTo(0);
    }

    /// <summary>Every comparison agrees with residual SQL and skips excluded pages.</summary>
    /// <param name="operation">Comparison token.</param>
    /// <returns>Verification task.</returns>
    [Test]
    [Arguments("=")]
    [Arguments("!=")]
    [Arguments("<>")]
    [Arguments("<")]
    [Arguments("<=")]
    [Arguments(">")]
    [Arguments(">=")]
    public async Task ComparisonBoundaries(string operation)
    {
        foreach (var value in new[] { long.MinValue, int.MinValue, -1L, 0L, 1L, Wire42, Wire42 + 1L, int.MaxValue, long.MaxValue })
        {
            await using var stream = Fixture();
            var predicate = string.Create(System.Globalization.CultureInfo.InvariantCulture, $"x {operation} {value}");
            var optimized = await CountQuery(stream, $"SELECT x FROM read_parquet('input') WHERE {predicate}");
            var bytes = stream.ReadBytes;
            var residual = await CountQuery(stream, $"SELECT x FROM read_parquet('input') WHERE {predicate}", false);
            await Assert.That(optimized).IsEqualTo(residual);
            if (optimized < Wire2)
            {
                await Assert.That(stream.ReadBytes - bytes).IsGreaterThan(bytes);
            }
        }
    }

    /// <summary>Optional values, all-null groups, and singleton bounds retain SQL null semantics.</summary>
    /// <returns>Verification task.</returns>
    [Test]
    public async Task NullableComparisons()
    {
        foreach (var operation in new[] { "=", "!=", "<>", "<", "<=", ">", ">=" })
        {
            foreach (var value in new[] { "NULL", "1", "42" })
            {
                await using var stream = Fixture(nullable: true);
                var predicate = $"x {operation} {value}";
                var optimized = await CountQuery(stream, $"SELECT x FROM read_parquet('input') WHERE {predicate}");
                var residual = await CountQuery(stream, $"SELECT x FROM read_parquet('input') WHERE {predicate}", false);
                await Assert.That(optimized).IsEqualTo(residual);
            }
        }
    }

    /// <summary>Non-singleton bounds cannot exclude unequal rows and inexact bounds fail open.</summary>
    /// <param name="value">Comparison literal.</param>
    /// <returns>Verification task.</returns>
    [Test]
    [Arguments("1")]
    [Arguments("42")]
    public async Task RetainsUncertainComparisons(string value)
    {
        foreach (var operation in new[] { "=", "!=", "<>", "<", "<=", ">", ">=" })
        {
            for (var scenario = 0; scenario <= Wire5; scenario++)
            {
                await using var stream = Fixture(scenario: scenario, mutate: static metadata =>
                {
                    var stats = (Dictionary<int, object>)Detail(metadata)[Wire12];
                    stats[Wire5] = BitConverter.GetBytes(Wire42);
                });
                var predicate = $"x {operation} {value}";
                var optimized = await CountQuery(stream, $"SELECT x FROM read_parquet('input') WHERE {predicate}");
                var residual = await CountQuery(stream, $"SELECT x FROM read_parquet('input') WHERE {predicate}", false);
                await Assert.That(optimized).IsEqualTo(residual);
            }
        }
    }

    /// <summary>Provides the exact-bound fixture for SQL budget checks.</summary>
    /// <returns>Two one-row groups with one required integer each.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static Stream CreateExactFixture() => Fixture();

    /// <summary>Creates two independent required integer pages and exact footer bounds.</summary>
    /// <param name="exact">Whether bounds are exact.</param>
    /// <param name="scenario">Statistics mutation.</param>
    /// <param name="mutate">Optional footer mutation.</param>
    /// <param name="nullable">Include optional values and an all-null row group.</param>
    /// <returns>Seekable file.</returns>
    internal static CountingStream Fixture(bool exact = true, int scenario = 0, Action<Dictionary<int, object>>? mutate = null, bool nullable = false)
    {
        var stream = new CountingStream();
        stream.Write("PAR1"u8);
        var groups = new List<object>();
        foreach (var number in (nullable ? new[] { 0, 1, Wire42 } : new[] { 1, Wire42 }))
        {
            var page = Convert.FromHexString("1500150815082C150215001506150600002A000000");
            BinaryPrimitives.WriteInt32LittleEndian(page.AsSpan(page.Length - sizeof(int)), number);
            if (nullable)
            {
                page = NullablePage(number);
            }

            var offset = stream.Position;
            stream.Write(page);
            var bytes = new byte[sizeof(int)];
            BinaryPrimitives.WriteInt32LittleEndian(bytes, number);
            var stats = new Dictionary<int, object> { [Wire5] = bytes, [Wire6] = bytes, [Wire7] = exact, [Wire8] = exact };
            if (nullable && number == 0)
            {
                stats.Clear();
                stats[Wire3] = 1L;
            }

            MutateStatistics(stats, scenario);
            var detail = new Dictionary<int, object>
            {
                [1] = 1, [Wire3] = new List<object> { "x"u8.ToArray() }, [Wire4] = 0,
                [Wire5] = 1L, [Wire7] = (long)page.Length, [Wire9] = offset, [Wire12] = stats,
            };
            groups.Add(new Dictionary<int, object> { [1] = new List<object> { new Dictionary<int, object> { [Wire3] = detail } }, [Wire3] = 1L });
        }

        var field = new Dictionary<int, object> { [1] = 1, [Wire3] = nullable ? 1 : 0, [Wire4] = "x"u8.ToArray() };
        var metadata = new Dictionary<int, object>
        {
            [Wire2] = new List<object> { new Dictionary<int, object> { [Wire5] = 1 }, field },
            [Wire3] = (long)groups.Count, [Wire4] = groups,
            [Wire7] = new List<object> { new Dictionary<int, object> { [1] = new Dictionary<int, object>() } },
        };
        mutate?.Invoke(metadata);
        var start = stream.Position;
        Struct(stream, metadata);
        var length = new byte[sizeof(int)];
        BinaryPrimitives.WriteInt32LittleEndian(length, (int)(stream.Position - start));
        stream.Write(length);
        stream.Write("PAR1"u8);
        return stream;
    }

    /// <summary>Gets first column chunk.</summary>
    /// <param name="metadata">Footer.</param>
    /// <returns>Chunk.</returns>
    private static Dictionary<int, object> Chunk(Dictionary<int, object> metadata)
    {
        var group = (Dictionary<int, object>)((List<object>)metadata[Wire4])[0];
        return (Dictionary<int, object>)((List<object>)group[1])[0];
    }

    /// <summary>Gets fixture leaf metadata.</summary>
    /// <param name="metadata">Footer.</param>
    /// <returns>Leaf.</returns>
    private static Dictionary<int, object> Field(Dictionary<int, object> metadata) => (Dictionary<int, object>)((List<object>)metadata[Wire2])[1];

    /// <summary>Gets first chunk metadata.</summary>
    /// <param name="metadata">Footer.</param>
    /// <returns>Chunk detail.</returns>
    private static Dictionary<int, object> Detail(Dictionary<int, object> metadata)
    {
        var group = (Dictionary<int, object>)((List<object>)metadata[Wire4])[0];
        var chunk = (Dictionary<int, object>)((List<object>)group[1])[0];
        return (Dictionary<int, object>)chunk[Wire3];
    }

    /// <summary>Counts materialized query rows.</summary>
    /// <param name="stream">File.</param>
    /// <param name="sql">Query.</param>
    /// <param name="pruning">Whether row group pruning is enabled.</param>
    /// <returns>Row count.</returns>
    private static async Task<int> CountQuery(Stream stream, string sql, bool pruning = true)
    {
        var count = 0;
        await foreach (var row in stream.QueryParquetAsync(sql, null, new ParquetScanOptions { EnableRowGroupPruning = pruning }, default))
        {
            count += row.Count;
        }

        return count;
    }

    /// <summary>Encodes an independent optional integer page with one definition level.</summary>
    /// <param name="number">Value or zero for SQL null.</param>
    /// <returns>Page header and payload.</returns>
    private static byte[] NullablePage(int number)
    {
        using var payload = new MemoryStream();
        payload.Write(BitConverter.GetBytes(Wire2));
        payload.WriteByte(Wire2);
        payload.WriteByte(number == 0 ? (byte)0 : (byte)1);
        if (number != 0)
        {
            payload.Write(BitConverter.GetBytes(number));
        }

        using var page = new MemoryStream();
        Struct(page, new Dictionary<int, object>
        {
            [1] = 0, [Wire2] = (int)payload.Length, [Wire3] = (int)payload.Length,
            [Wire5] = new Dictionary<int, object> { [1] = 1, [Wire2] = 0, [Wire3] = Wire3, [Wire4] = Wire3 },
        });
        payload.Position = 0;
        payload.CopyTo(page);
        return page.ToArray();
    }

    /// <summary>Applies malformed statistics variants.</summary>
    /// <param name="stats">Statistics.</param>
    /// <param name="scenario">Mutation.</param>
    private static void MutateStatistics(Dictionary<int, object> stats, int scenario)
    {
        switch (scenario)
        {
            case 1:
                {
                    _ = stats.Remove(Wire6);
                    break;
                }

            case Wire2:
                {
                    stats[Wire5] = Array.Empty<byte>();
                    break;
                }

            case Wire3:
                {
                    stats[Wire7] = false;
                    break;
                }

            case Wire4:
                {
                    stats[Wire8] = false;
                    break;
                }

            case Wire5:
                {
                    stats[Wire6] = new byte[] { Wire127, Wire127, Wire127, 0 };
                    break;
                }
        }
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
                    Varint(stream, (uint)((number << 1) ^ (number >> Wire31)));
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

    /// <summary>Counts physical reads for group exclusion verification.</summary>
    internal sealed class CountingStream : MemoryStream
    {
        /// <summary>Gets bytes read through asynchronous reads.</summary>
        public long ReadBytes { get; private set; }

        /// <inheritdoc/>
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            var count = await base.ReadAsync(buffer, cancellationToken);
            ReadBytes += count;
            return count;
        }
    }
}
