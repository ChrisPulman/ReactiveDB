// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Immutable;

namespace ReactiveDB.Tests;

/// <summary>Repeated identifier projections remain stable across compressed row groups.</summary>
public sealed class ParquetIdCollectionGroupsTests
{
    /// <summary>Fixture name for ordinal.</summary>
    private const string OrdinalName = "ordinal";

    /// <summary>Fixture name for values.</summary>
    private const string ValuesName = "values";

    /// <summary>Number of fixture rows.</summary>
    private const int RowCount = 137;

    /// <summary>Rows per compressed group.</summary>
    private const int GroupSize = 11;

    /// <summary>Identifier for the flat field.</summary>
    private const int FlatId = 71;

    /// <summary>Identifier for the repeated leaf.</summary>
    private const int LeafId = 72;

    /// <summary>Repeated values per populated row.</summary>
    private const int ValueCount = 3;

    /// <summary>Reads every group while retaining previously yielded rows.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RetainsRepeatedAndFlatValuesAcrossCompressedGroups()
    {
        await using var stream = await CreateAsync();
        var rows = await Parquet.ReadByFieldIdAsync(stream, Projection(), default).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(RowCount);
        for (var index = 0; index < rows.Length; index++)
        {
            await Assert.That(rows[index][OrdinalName]).IsEqualTo(index);
            await Assert.That(rows[index][ValuesName]).IsTypeOf<ImmutableArray<object?>>();
            var values = (ImmutableArray<object?>)rows[index][ValuesName]!;
            await Assert.That(values.Length).IsEqualTo(ValueCount);
            await Assert.That(values[0]).IsEqualTo(index);
            await Assert.That(values[1]).IsNull();
            await Assert.That(values[ValueCount - 1]).IsEqualTo(-index);
        }
    }

    /// <summary>Cancels after crossing a group boundary and preserves retained values.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CancelsAfterGroupBoundaryWithoutChangingRetainedRow()
    {
        await using var stream = await CreateAsync();
        using var cancellation = new CancellationTokenSource();
        await using var cursor = Parquet.ReadByFieldIdAsync(stream, Projection(), cancellation.Token).GetAsyncEnumerator();
        await Assert.That(await cursor.MoveNextAsync()).IsTrue();
        var retained = cursor.Current;
        for (var index = 0; index < GroupSize; index++)
        {
            await Assert.That(await cursor.MoveNextAsync()).IsTrue();
        }

        await cancellation.CancelAsync();
        await Assert.That(async () => await cursor.MoveNextAsync()).Throws<OperationCanceledException>();
        await Assert.That(retained[OrdinalName]).IsEqualTo(0);
        var values = (ImmutableArray<object?>)retained[ValuesName]!;
        await Assert.That(values.Length).IsEqualTo(ValueCount);
        await Assert.That(values[0]).IsEqualTo(0);
        await Assert.That(values[1]).IsNull();
        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>Creates alias bindings for repeated and flat leaves.</summary>
    /// <returns>Projection aliases.</returns>
    private static Dictionary<string, int> Projection() => new() { [OrdinalName] = FlatId, [ValuesName] = LeafId };

    /// <summary>Creates a compressed file containing multiple row groups.</summary>
    /// <returns>The caller-owned fixture stream.</returns>
    private static async Task<MemoryStream> CreateAsync()
    {
        var rows = new List<IReadOnlyDictionary<string, object?>>();
        for (var index = 0; index < RowCount; index++)
        {
            rows.Add(new Dictionary<string, object?> { ["id"] = index, ["items"] = new object?[] { index, null, -index } });
        }

        ParquetField[] fields =
        [
            ParquetField.Scalar("id", typeof(int)).AsRequired().WithFieldId(FlatId),
            ParquetField.List("items", ParquetField.Scalar("element", typeof(int)).WithFieldId(LeafId)),
        ];
        var stream = new MemoryStream();
        var options = new ParquetWriteOptions { Compression = ParquetCompression.Snappy, RowGroupSize = GroupSize, WritePageChecksums = true };
        await Parquet.WriteFieldsAsync(rows.ToAsyncEnumerable(), fields, stream, options, default);
        return stream;
    }
}
