// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks distinct key compaction across validity words and output batches.</summary>
public sealed class IntegerSetDistinctBoundaryTests
{
    /// <summary>Number of unique keys in the first input batch.</summary>
    private const int UniqueRows = 4097;

    /// <summary>Maximum number of rows in an output batch.</summary>
    private const int OutputLimit = 2048;

    /// <summary>Index of the null key at a validity word boundary.</summary>
    private const int NullRow = 64;

    /// <summary>Offset used to distinguish the first payload for each key.</summary>
    private const int PayloadOffset = 10_000;

    /// <summary>Offset used to distinguish later duplicate payloads.</summary>
    private const int DuplicatePayloadOffset = 20_000;

    /// <summary>Index of the key column.</summary>
    private const int KeyColumn = 0;

    /// <summary>Number of columns in each row.</summary>
    private const int Columns = 2;

    /// <summary>Retains the first payload for every key across output and validity boundaries.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DistinctKeysCompactAcrossBatchAndValidityBoundaries()
    {
        var first = new (int? A, int? B)[UniqueRows];
        for (var row = 0; row < first.Length; row++)
        {
            first[row] = (row == NullRow ? null : row, row + PayloadOffset);
        }

        var duplicates = new (int? A, int? B)[NullRow + 1];
        for (var row = 0; row < duplicates.Length; row++)
        {
            duplicates[row] = (row == NullRow ? null : row, row + DuplicatePayloadOffset);
        }

        IntegerSetBatch[] input = [IntegerSetWideData.Pair(first), IntegerSetWideData.Pair(duplicates)];
        int[] keyColumns = [KeyColumn];
        var output = new List<IntegerSetBatch>();
        await foreach (var batch in input.ToAsyncEnumerable().DistinctByBatchesAsync(keyColumns, CancellationToken.None))
        {
            await Assert.That(batch.Count > 0).IsTrue();
            await Assert.That(batch.Count <= OutputLimit).IsTrue();
            await Assert.That(batch.ColumnCount).IsEqualTo(Columns);
            for (var column = 0; column < Columns; column++)
            {
                await Assert.That(batch[column].Selection.HasValue).IsFalse();
                await Assert.That(batch[column].Values.Length).IsEqualTo(batch.Count);
            }

            output.Add(batch);
        }

        await Assert.That(output.Count > 1).IsTrue();
        var actual = await IntegerSetWideData.Read(output.ToAsyncEnumerable());
        await Assert.That(actual.Length).IsEqualTo(UniqueRows);
        for (var row = 0; row < first.Length; row++)
        {
            await Assert.That(actual[row]).IsEqualTo(first[row]);
        }
    }
}
