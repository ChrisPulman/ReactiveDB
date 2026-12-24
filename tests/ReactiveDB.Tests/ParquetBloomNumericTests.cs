// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks writer Bloom filters against independently encoded physical numeric values.</summary>
public sealed class ParquetBloomNumericTests
{
    /// <summary>Bytes in a single split-block filter.</summary>
    private const int FilterBytes = 32;

    /// <summary>Number of row groups in the fixture.</summary>
    private const int GroupCount = 3;

    /// <summary>All-null row group index.</summary>
    private const int NullGroup = 2;

    /// <summary>Numeric schema and independent little-endian physical bytes.</summary>
    private static readonly NumericCase[] Cases =
    [
        new("i8", typeof(sbyte), sbyte.MinValue, sbyte.MaxValue, "80FFFFFF", "7F000000"),
        new("u8", typeof(byte), byte.MinValue, byte.MaxValue, "00000000", "FF000000"),
        new("i16", typeof(short), short.MinValue, short.MaxValue, "0080FFFF", "FF7F0000"),
        new("u16", typeof(ushort), ushort.MinValue, ushort.MaxValue, "00000000", "FFFF0000"),
        new("i32", typeof(int), int.MinValue, int.MaxValue, "00000080", "FFFFFF7F"),
        new("u32", typeof(uint), uint.MinValue, uint.MaxValue, "00000000", "FFFFFFFF"),
        new("i64", typeof(long), long.MinValue, long.MaxValue, "0000000000000080", "FFFFFFFFFFFFFF7F"),
        new("u64", typeof(ulong), ulong.MinValue, ulong.MaxValue, "0000000000000000", "FFFFFFFFFFFFFFFF"),
        new("f32", typeof(float), -1.25F, 1.5F, "0000A0BF", "0000C03F"),
        new("f64", typeof(double), -2.5D, 3.75D, "00000000000004C0", "0000000000000E40"),
        new("day", typeof(DateOnly), new DateOnly(1969, 12, 31), new DateOnly(2000, 1, 1), "FFFFFFFF", "CD2A0000"),
    ];

    /// <summary>Checks every physical type and an all-null group with public filter and probe APIs.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NumericValuesInDistinctGroups()
    {
        var schema = new Dictionary<string, Type>();
        var first = new Dictionary<string, object?>();
        var second = new Dictionary<string, object?>();
        var empty = new Dictionary<string, object?>();
        foreach (var item in Cases)
        {
            schema.Add(item.Name, item.Type);
            first.Add(item.Name, item.First);
            second.Add(item.Name, item.Second);
            empty.Add(item.Name, null);
        }

        IReadOnlyDictionary<string, object?>[] input = [first, second, empty];
        await using var stream = new MemoryStream();
        var options = new ParquetWriteOptions { RowGroupSize = 1, BloomFilterBytes = FilterBytes };
        var written = await Parquet.WriteAsync(input.ToAsyncEnumerable(), schema, stream, options, CancellationToken.None);
        await Assert.That(written).IsEqualTo(GroupCount);
        await CheckRowsAsync(stream, input);
        foreach (var item in Cases)
        {
            await CheckFilterAsync(stream, item);
        }
    }

    /// <summary>Confirms that the values used for membership are actually stored.</summary>
    /// <param name="stream">Written file.</param>
    /// <param name="expected">Expected row values.</param>
    /// <returns>Assertion completion.</returns>
    private static async Task CheckRowsAsync(MemoryStream stream, IReadOnlyDictionary<string, object?>[] expected)
    {
        stream.Position = 0;
        var rows = await Parquet.ReadAsync(stream, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(GroupCount);
        for (var row = 0; row < expected.Length; row++)
        {
            foreach (var item in Cases)
            {
                await Assert.That(rows[row][item.Name]).IsEqualTo(expected[row][item.Name]);
            }
        }
    }

    /// <summary>Probes both present physical values and verifies the empty group rejects them.</summary>
    /// <param name="stream">Written file.</param>
    /// <param name="item">Numeric column and encoded values.</param>
    /// <returns>Assertion completion.</returns>
    private static async Task CheckFilterAsync(MemoryStream stream, NumericCase item)
    {
        var first = Convert.FromHexString(item.FirstHex);
        var second = Convert.FromHexString(item.SecondHex);
        stream.Position = 0;
        var filters = await Parquet.ReadBloomFiltersAsync(stream, [item.Name], CancellationToken.None);
        await Assert.That(filters.Count).IsEqualTo(GroupCount);
        await Assert.That(filters[0]).IsNotNull();
        await Assert.That(filters[1]).IsNotNull();
        await Assert.That(filters[NullGroup]).IsNotNull();
        await Assert.That(filters[0]!.MightContain(first)).IsTrue();
        await Assert.That(filters[1]!.MightContain(second)).IsTrue();
        await Assert.That(filters[NullGroup]!.MightContain(first)).IsFalse();
        await Assert.That(filters[NullGroup]!.MightContain(second)).IsFalse();

        stream.Position = 0;
        var firstProbe = await Parquet.ProbeBloomFiltersAsync(stream, [item.Name], first, CancellationToken.None);
        await Assert.That(firstProbe.Count).IsEqualTo(GroupCount);
        await Assert.That(firstProbe[0]!.Value).IsTrue();
        await Assert.That(firstProbe[NullGroup]!.Value).IsFalse();
        stream.Position = 0;
        var secondProbe = await Parquet.ProbeBloomFiltersAsync(stream, [item.Name], second, CancellationToken.None);
        await Assert.That(secondProbe[1]!.Value).IsTrue();
        await Assert.That(secondProbe[NullGroup]!.Value).IsFalse();
    }

    /// <summary>Pairs typed logical values with their expected Parquet physical encodings.</summary>
    /// <param name="Name">Column name.</param>
    /// <param name="Type">Declared CLR type.</param>
    /// <param name="First">First row value.</param>
    /// <param name="Second">Second row value.</param>
    /// <param name="FirstHex">First raw physical value.</param>
    /// <param name="SecondHex">Second raw physical value.</param>
    private sealed record NumericCase(string Name, Type Type, object First, object Second, string FirstHex, string SecondHex);
}
