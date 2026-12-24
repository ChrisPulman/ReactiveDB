// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks that projected scans validate and advance past every scalar Avro kind.</summary>
public sealed class AvroColumnScalarSkipTests
{
    /// <summary>Number of records across full and partial blocks.</summary>
    private const int RowCount = 5;

    /// <summary>Records per block.</summary>
    private const int BlockRecords = 2;

    /// <summary>Selected range length across a block boundary.</summary>
    private const int RangeCount = 3;

    /// <summary>Selected trailing field name.</summary>
    private const string Tail = "tail";

    /// <summary>All scalar types occur before the requested trailing integer.</summary>
    private const string Schema = """
        {"type":"record","name":"Scalars","fields":[
          {"name":"nothing","type":"null"},
          {"name":"flag","type":"boolean"},
          {"name":"integer","type":"int"},
          {"name":"wide","type":"long"},
          {"name":"single","type":"float"},
          {"name":"real","type":"double"},
          {"name":"text","type":"string"},
          {"name":"blob","type":"bytes"},
          {"name":"choice","type":{"type":"enum","name":"Choice","symbols":["A","B"]}},
          {"name":"fixed","type":{"type":"fixed","name":"FixedBytes","size":3}},
          {"name":"tail","type":"int"}]}
        """;

    /// <summary>Raw and logical full and ranged scans skip scalar values and return only trailing fields.</summary>
    /// <param name="codec">Block compression codec.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(AvroCodec.None)]
    [Arguments(AvroCodec.Deflate)]
    [Arguments(AvroCodec.Snappy)]
    [Arguments(AvroCodec.Zstandard)]
    public async Task ScalarFieldsBeforeProjection(AvroCodec codec)
    {
        var records = new IReadOnlyDictionary<string, object?>[RowCount];
        for (var index = 0; index < records.Length; index++)
        {
            records[index] = Record(index);
        }

        await using var stream = new MemoryStream();
        await AvroFile.WriteAsync(stream, Schema, records.ToAsyncEnumerable(), codec, BlockRecords, CancellationToken.None);
        var fileIndex = await AvroFile.ReadIndexAsync(stream, CancellationToken.None);
        var raw = await AvroFile.ReadColumnsAsync(stream, fileIndex, [Tail], CancellationToken.None).ToArrayAsync();
        await CheckAsync(raw, 0, RowCount);
        var logical = await AvroFile.ReadColumnsLogicalAsync(stream, fileIndex, [Tail], CancellationToken.None).ToArrayAsync();
        await CheckAsync(logical, 0, RowCount);
        var range = await AvroFile.ReadRangeColumnsAsync(stream, fileIndex, 1, RangeCount, [Tail], CancellationToken.None).ToArrayAsync();
        await CheckAsync(range, 1, RangeCount);
        var logicalRange = await AvroFile.ReadRangeColumnsLogicalAsync(stream, fileIndex, 1, RangeCount, [Tail], CancellationToken.None).ToArrayAsync();
        await CheckAsync(logicalRange, 1, RangeCount);
        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>Creates one record with varied valid scalar values.</summary>
    /// <param name="index">Record ordinal.</param>
    /// <returns>Record containing every scalar kind.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static Dictionary<string, object?> Record(int index) => new()
    {
        ["nothing"] = null,
        ["flag"] = (index & 1) == 0,
        ["integer"] = int.MinValue + index,
        ["wide"] = long.MaxValue - index,
        ["single"] = index == 0 ? float.NaN : (float)index,
        ["real"] = index == 0 ? double.NegativeInfinity : (double)-index,
        ["text"] = index == 0 ? string.Empty : "é😀",
        ["blob"] = index == 0 ? Array.Empty<byte>() : new byte[] { (byte)index, byte.MaxValue },
        ["choice"] = (index & 1) == 0 ? "A" : "B",
        ["fixed"] = new byte[] { 0, (byte)index, byte.MaxValue },
        [Tail] = index,
    };

    /// <summary>Checks every selected record and confirms no excluded fields are returned.</summary>
    /// <param name="rows">Projected records.</param>
    /// <param name="first">First expected ordinal.</param>
    /// <param name="count">Expected record count.</param>
    /// <returns>Test completion.</returns>
    private static async Task CheckAsync(IReadOnlyDictionary<string, object?>[] rows, int first, int count)
    {
        await Assert.That(rows.Length).IsEqualTo(count);
        for (var index = 0; index < rows.Length; index++)
        {
            await Assert.That(rows[index].Count).IsEqualTo(1);
            await Assert.That(rows[index][Tail]).IsEqualTo(first + index);
        }
    }
}
