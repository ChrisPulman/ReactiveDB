// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Round-trips every writable logical type, nulls and boundary values through every codec.</summary>
public sealed class ParquetSchemaFidelityTests
{
    /// <summary>Binary column name.</summary>
    private const string Bytes = "bytes";

    /// <summary>Maximum byte value used inside binary payloads.</summary>
    private const byte High = byte.MaxValue;

    /// <summary>Gets the declared writer schema covering every supported CLR type.</summary>
    private static Dictionary<string, Type> Schema { get; } = new()
    {
        ["flag"] = typeof(bool),
        ["i8"] = typeof(sbyte),
        ["u8"] = typeof(byte),
        ["i16"] = typeof(short),
        ["u16"] = typeof(ushort),
        ["i32"] = typeof(int),
        ["u32"] = typeof(uint),
        ["i64"] = typeof(long),
        ["u64"] = typeof(ulong),
        ["f32"] = typeof(float),
        ["f64"] = typeof(double),
        ["day"] = typeof(DateOnly),
        ["text"] = typeof(string),
        [Bytes] = typeof(byte[]),
        ["id"] = typeof(Guid),
    };

    /// <summary>Writes then reads all supported types with exact value and null fidelity.</summary>
    /// <param name="compression">The page codec.</param>
    /// <param name="dictionary">Whether string dictionary encoding is enabled.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(ParquetCompression.Uncompressed, false)]
    [Arguments(ParquetCompression.Uncompressed, true)]
    [Arguments(ParquetCompression.Snappy, true)]
    [Arguments(ParquetCompression.Gzip, false)]
    [Arguments(ParquetCompression.Brotli, false)]
    [Arguments(ParquetCompression.Lz4Raw, true)]
    [Arguments(ParquetCompression.Zstandard, false)]
    public async Task RoundTripsEveryWritableType(ParquetCompression compression, bool dictionary)
    {
        var expected = Rows();
        await using var stream = new MemoryStream();
        var written = await Parquet.WriteAsync(expected.ToAsyncEnumerable(), Schema, stream, compression, true, dictionary, CancellationToken.None);
        await Assert.That(written).IsEqualTo(expected.Length);
        stream.Position = 0;
        var actual = await Parquet.ReadAsync(stream, CancellationToken.None).ToArrayAsync();
        await Assert.That(actual.Length).IsEqualTo(expected.Length);
        for (var row = 0; row < expected.Length; row++)
        {
            await Assert.That(actual[row].Keys).IsEquivalentTo(Schema.Keys);
            foreach (var (name, value) in expected[row])
            {
                var read = actual[row][name];
                await Assert.That(Same(value, read)).IsTrue().Because($"row {row} column {name} read {read}");
            }
        }

        stream.Position = 0;
        var schema = await stream.QuerySchemaAsync("SELECT name, type FROM parquet_schema('input') WHERE name <> 'schema'", CancellationToken.None).ToArrayAsync();
        await Assert.That(schema.Length).IsEqualTo(Schema.Count);
    }

    /// <summary>An empty result keeps its declared schema.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task EmptyResultKeepsSchema()
    {
        await using var stream = new MemoryStream();
        var written = await Parquet.WriteAsync(Array.Empty<IReadOnlyDictionary<string, object?>>().ToAsyncEnumerable(), Schema, stream, CancellationToken.None);
        await Assert.That(written).IsEqualTo(0L);
        stream.Position = 0;
        await Assert.That((await Parquet.ReadAsync(stream, CancellationToken.None).ToArrayAsync()).Length).IsEqualTo(0);
        stream.Position = 0;
        var count = await stream.QueryParquetAsync("SELECT count(*) AS n FROM read_parquet('input')", CancellationToken.None).SingleAsync();
        await Assert.That(count["n"]).IsEqualTo(0L);
        stream.Position = 0;
        var metadata = await Parquet.ReadFileMetadataAsync(stream, CancellationToken.None);
        await Assert.That(metadata.RowCount).IsEqualTo(0L);
        await Assert.That(metadata.ColumnCount).IsEqualTo(Schema.Count);
        stream.Position = 0;
        var fields = await stream.QuerySchemaAsync("SELECT name FROM parquet_schema('input') WHERE name <> 'schema'", CancellationToken.None).ToArrayAsync();
        var names = new List<string>();
        foreach (var field in fields)
        {
            names.Add((string)field["name"]!);
        }

        await Assert.That(names).IsEquivalentTo(Schema.Keys);
    }

    /// <summary>Compares written and read values exactly, including NaN, signed zero and bytes.</summary>
    /// <param name="expected">The written value.</param>
    /// <param name="actual">The read value.</param>
    /// <returns>Whether the values are identical.</returns>
    private static bool Same(object? expected, object? actual) => (expected, actual) switch
    {
        (null, null) => true,
        (byte[] left, byte[] right) => left.AsSpan().SequenceEqual(right),
        (double left, double right) => BitConverter.DoubleToInt64Bits(left) == BitConverter.DoubleToInt64Bits(right),
        (float left, float right) => BitConverter.SingleToInt32Bits(left) == BitConverter.SingleToInt32Bits(right),
        _ => Equals(expected, actual),
    };

    /// <summary>Builds maximum, null and minimum boundary rows.</summary>
    /// <returns>The rows.</returns>
    private static IReadOnlyDictionary<string, object?>[] Rows() =>
    [
        new Dictionary<string, object?>
        {
            ["flag"] = true, ["i8"] = sbyte.MaxValue, ["u8"] = byte.MaxValue, ["i16"] = short.MaxValue, ["u16"] = ushort.MaxValue,
            ["i32"] = int.MaxValue, ["u32"] = uint.MaxValue, ["i64"] = long.MaxValue, ["u64"] = ulong.MaxValue,
            ["f32"] = float.PositiveInfinity, ["f64"] = double.NaN, ["day"] = DateOnly.MaxValue, ["text"] = "東京😀 O'Brien",
            [Bytes] = new byte[] { 0, 0, High, 0 }, ["id"] = Guid.Parse("00112233-4455-6677-8899-aabbccddeeff"),
        },
        new Dictionary<string, object?>
        {
            ["flag"] = null, ["i8"] = null, ["u8"] = null, ["i16"] = null, ["u16"] = null, ["i32"] = null, ["u32"] = null, ["i64"] = null,
            ["u64"] = null, ["f32"] = null, ["f64"] = null, ["day"] = null, ["text"] = null, [Bytes] = null, ["id"] = null,
        },
        new Dictionary<string, object?>
        {
            ["flag"] = false, ["i8"] = sbyte.MinValue, ["u8"] = byte.MinValue, ["i16"] = short.MinValue, ["u16"] = ushort.MinValue,
            ["i32"] = int.MinValue, ["u32"] = uint.MinValue, ["i64"] = long.MinValue, ["u64"] = ulong.MinValue,
            ["f32"] = -0F, ["f64"] = double.NegativeInfinity, ["day"] = DateOnly.MinValue, ["text"] = string.Empty,
            [Bytes] = Array.Empty<byte>(), ["id"] = Guid.Empty,
        },
    ];
}
