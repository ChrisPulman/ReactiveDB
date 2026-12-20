// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies that nested limits include absent list markers and repeated elements.</summary>
public sealed class ParquetNestedLimitTests
{
    /// <summary>Null and empty lists each contribute one marker, followed by three elements.</summary>
    private const int PhysicalValues = 5;

    /// <summary>Number of logical list rows.</summary>
    private const int LogicalRows = 3;

    /// <summary>Reads all three list shapes with exactly enough physical values.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task AcceptsExactPhysicalCount()
    {
        await using var stream = new MemoryStream();
        await WriteListsAsync(stream);
        var limits = new ParquetReadLimits(stream.Length, LogicalRows, PhysicalValues, long.MaxValue);
        var rows = await Parquet.ReadAsync(stream, limits, CancellationToken.None).ToArrayAsync();
        await Assert.That(ParquetValueText.RenderAll(rows)).IsEquivalentTo(["{items:null}", "{items:[]}", "{items:[1,null,1]}"]);
    }

    /// <summary>Rejects the whole group before yielding even its leading null list.</summary>
    /// <param name="values">Physical value allowance.</param>
    /// <param name="bytes">Uncompressed payload allowance.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(PhysicalValues - 1, long.MaxValue)]
    [Arguments(PhysicalValues, 1L)]
    public async Task RejectsGroupBeforeFirstRow(int values, long bytes)
    {
        await using var stream = new MemoryStream();
        await WriteListsAsync(stream);
        var limits = new ParquetReadLimits(stream.Length, LogicalRows, values, bytes);
        await using var cursor = Parquet.ReadAsync(stream, limits, CancellationToken.None).GetAsyncEnumerator();
        await Assert.That(async () => await cursor.MoveNextAsync()).Throws<InvalidDataException>();
    }

    /// <summary>Writes a single row group with nullable lists and nullable elements.</summary>
    /// <param name="stream">Parquet destination.</param>
    /// <returns>Write completion.</returns>
    private static async Task WriteListsAsync(Stream stream)
    {
        const string items = "items";
        ParquetField[] fields = [ParquetField.List(items, ParquetField.Scalar("element", typeof(int)))];
        IReadOnlyDictionary<string, object?>[] rows =
        [
            new Dictionary<string, object?> { [items] = null },
            new Dictionary<string, object?> { [items] = Array.Empty<object?>() },
            new Dictionary<string, object?> { [items] = new object?[] { 1, null, 1 } },
        ];
        _ = await Parquet.WriteFieldsAsync(rows.ToAsyncEnumerable(), fields, stream, CancellationToken.None);
    }
}
