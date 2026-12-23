// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks wide row equality and validity compaction across multiple output batches.</summary>
public sealed class IntegerSetWideBoundaryTests
{
    /// <summary>Number of logical input rows.</summary>
    private const int InputRows = 4097;

    /// <summary>Number of leading rows removed during compaction.</summary>
    private const int RemovedRows = 5;

    /// <summary>Number of columns in each row.</summary>
    private const int Columns = 3;

    /// <summary>Maximum number of rows in an output batch.</summary>
    private const int OutputLimit = 2048;

    /// <summary>Value repeated in the first column.</summary>
    private const int FirstValue = 17;

    /// <summary>Value repeated in the second column.</summary>
    private const int SecondValue = 29;

    /// <summary>Number of validity bits packed in one word.</summary>
    private const int ValidityWordSize = 64;

    /// <summary>Number of trailing rows probed for null validity.</summary>
    private const int TrailingProbes = 2;

    /// <summary>Removes rows distinguished only by their final column and repacks null validity.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task ExceptAllCompactsWideRowsAcrossWordAndBatchBoundaries()
    {
        const int ProbeWidth = 3;
        int[] boundaries = [ValidityWordSize, ValidityWordSize + RemovedRows, OutputLimit, OutputLimit + RemovedRows];
        var first = new int?[InputRows];
        var second = new int?[InputRows];
        var last = new int?[InputRows];
        for (var row = 0; row < InputRows; row++)
        {
            first[row] = FirstValue;
            second[row] = SecondValue;
            last[row] = row;
        }

        foreach (var boundary in boundaries)
        {
            Array.Clear(last, boundary - 1, ProbeWidth);
        }

        Array.Clear(last, InputRows - TrailingProbes, TrailingProbes);

        IntegerSetBatch[] left = [new(IntegerSetData.Batch(first), IntegerSetData.Batch(second), IntegerSetData.Batch(last))];
        IntegerSetBatch[] right = [new(IntegerSetData.Batch(first[..RemovedRows]), IntegerSetData.Batch(second[..RemovedRows]), IntegerSetData.Batch(last[..RemovedRows]))];
        var output = new List<IntegerSetBatch>();
        await foreach (var batch in left.ToAsyncEnumerable().SetBatchesAsync(right.ToAsyncEnumerable(), IntegerSetOperation.ExceptAll, CancellationToken.None))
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
        for (var column = 0; column < Columns; column++)
        {
            var batches = new IntegerBatch[output.Count];
            for (var index = 0; index < batches.Length; index++)
            {
                batches[index] = output[index][column];
            }

            var actual = await IntegerSetData.Read(batches.ToAsyncEnumerable());
            var source = column switch
            {
                0 => first,
                1 => second,
                _ => last,
            };
            await Assert.That(actual.Length).IsEqualTo(InputRows - RemovedRows);
            for (var row = 0; row < actual.Length; row++)
            {
                await Assert.That(actual[row]).IsEqualTo(source[row + RemovedRows]);
            }
        }
    }
}
