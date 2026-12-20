// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks cumulative flat Parquet budgets across a full group and a final partial group.</summary>
public sealed class ParquetFlatLimitTests
{
    /// <summary>Rows in the full group.</summary>
    private const int GroupSize = 2;

    /// <summary>Total row count.</summary>
    private const int Rows = GroupSize + 1;

    /// <summary>Physical values including the null reading.</summary>
    private const int Values = Rows * 2;

    /// <summary>Sequence column.</summary>
    private const string Id = "id";

    /// <summary>Nullable measurement column.</summary>
    private const string Reading = "reading";

    /// <summary>The same query can consume exactly the file, row and value limits on each enumeration.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task ReplaysExactLimits()
    {
        await using var source = new MemoryStream();
        await WriteFixtureAsync(source);
        var limits = new ParquetReadLimits(source.Length, Rows, Values, long.MaxValue);
        var sequence = Parquet.ReadAsync(source, limits, CancellationToken.None);
        const int passes = 2;
        for (var pass = 0; pass < passes; pass++)
        {
            source.Position = 0;
            var results = await sequence.ToArrayAsync();
            await Assert.That(results.Length).IsEqualTo(Rows);
            for (var row = 0; row < Rows; row++)
            {
                await Assert.That(results[row][Id]).IsEqualTo(row);
            }

            await Assert.That(results[^1][Reading]).IsNull();
        }
    }

    /// <summary>A one-byte shortfall rejects the file before the first seek or read.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task RejectsOversizedFile()
    {
        await using var source = new MemoryStream();
        await WriteFixtureAsync(source);
        var limits = new ParquetReadLimits(source.Length - 1, Rows, Values, long.MaxValue);
        await using var cursor = Parquet.ReadAsync(source, limits, CancellationToken.None).GetAsyncEnumerator();
        await Assert.That(async () => await cursor.MoveNextAsync()).Throws<InvalidDataException>();
        await Assert.That(source.Position).IsEqualTo(0L);
    }

    /// <summary>A one-row or one-value shortfall permits only the first group.</summary>
    /// <param name="maxRows">Row limit across groups.</param>
    /// <param name="maxValues">Physical value limit across columns and groups.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(Rows - 1, Values)]
    [Arguments(Rows, Values - 1)]
    public async Task RejectsFinalGroup(int maxRows, int maxValues)
    {
        await using var source = new MemoryStream();
        await WriteFixtureAsync(source);
        var limits = new ParquetReadLimits(source.Length, maxRows, maxValues, long.MaxValue);
        await using var cursor = Parquet.ReadAsync(source, limits, CancellationToken.None).GetAsyncEnumerator();
        for (var row = 0; row < GroupSize; row++)
        {
            await Assert.That(await cursor.MoveNextAsync()).IsTrue();
            await Assert.That(cursor.Current[Id]).IsEqualTo(row);
        }

        await Assert.That(async () => await cursor.MoveNextAsync()).Throws<InvalidDataException>();
        await Assert.That(source.CanRead).IsTrue();
    }

    /// <summary>Writes two scalar columns in plain encoding with a null in the final group.</summary>
    /// <param name="source">Buffer for the fixture.</param>
    /// <returns>Fixture completion.</returns>
    private static async Task WriteFixtureAsync(MemoryStream source)
    {
        ParquetField[] fields = [ParquetField.Scalar(Id, typeof(int)), ParquetField.Scalar(Reading, typeof(int))];
        var rows = new IReadOnlyDictionary<string, object?>[Rows];
        for (var index = 0; index < Rows; index++)
        {
            rows[index] = new Dictionary<string, object?> { [Id] = index, [Reading] = index == GroupSize ? null : index };
        }

        var options = new ParquetWriteOptions { RowGroupSize = GroupSize };
        _ = await Parquet.WriteFieldsAsync(rows.ToAsyncEnumerable(), fields, source, options, CancellationToken.None);
        var metadata = await Parquet.ReadFileMetadataAsync(source, CancellationToken.None);
        const int groups = 2;
        await Assert.That(metadata.RowGroupCount).IsEqualTo(groups);
        source.Position = 0;
    }
}
