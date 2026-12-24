// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks ownership of distinct key columns and output batches.</summary>
public sealed class IntegerSetDistinctOwnershipTests
{
    /// <summary>The first key column.</summary>
    private const int FirstColumn = 0;

    /// <summary>The second key column.</summary>
    private const int SecondColumn = 1;

    /// <summary>The first row value.</summary>
    private const int One = 1;

    /// <summary>The second row value.</summary>
    private const int Two = 2;

    /// <summary>The third row value.</summary>
    private const int Three = 3;

    /// <summary>A payload value.</summary>
    private const int Ten = 10;

    /// <summary>A payload value.</summary>
    private const int Twenty = 20;

    /// <summary>A payload value.</summary>
    private const int Thirty = 30;

    /// <summary>A duplicate row's distinct payload.</summary>
    private const int Ninety = 90;

    /// <summary>The value used to overwrite borrowed buffers.</summary>
    private const int Overwritten = 99;

    /// <summary>Mask for the first valid lane.</summary>
    private const ulong FirstValid = 1;

    /// <summary>Mask for two valid lanes.</summary>
    private const ulong BothValid = 3;

    /// <summary>The key selection is fixed when the query is created, even across enumerations.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DistinctByBatchesAsync_MutatedKeyColumns_UsesOriginalSelectionOnEveryEnumeration()
    {
        IntegerSetBatch[] source = [IntegerSetWideData.Pair((One, Ten), (One, Twenty), (Two, Ten))];
        int[] keys = [FirstColumn];
        var query = source.ToAsyncEnumerable().DistinctByBatchesAsync(keys, CancellationToken.None);
        keys[FirstColumn] = SecondColumn;

        (int? A, int? B)[] expected = [(One, Ten), (Two, Ten)];
        var first = await IntegerSetWideData.Read(query);
        var second = await IntegerSetWideData.Read(query);

        await Assert.That(first.AsSpan().SequenceEqual(expected)).IsTrue();
        await Assert.That(second.AsSpan().SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Retained results and distinct keys survive producer buffer reuse and repeated enumeration.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DistinctByBatchesAsync_ReusedProducerBuffers_ReturnsOwnedResults()
    {
        int[] keys = [FirstColumn];
        var query = ReusedSource().DistinctByBatchesAsync(keys, CancellationToken.None);
        var retained = new List<IntegerSetBatch>();
        await foreach (var batch in query)
        {
            retained.Add(batch);
        }

        (int? A, int? B)[] expected = [(One, Ten), (Two, null), (Three, Thirty)];
        var second = await IntegerSetWideData.Read(query);
        var firstAfterSecond = await IntegerSetWideData.Read(retained.ToAsyncEnumerable());

        await Assert.That(second.AsSpan().SequenceEqual(expected)).IsTrue();
        await Assert.That(firstAfterSecond.AsSpan().SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Yields two batches that share both value buffers and a validity buffer.</summary>
    /// <returns>The batches backed by reused buffers.</returns>
    private static async IAsyncEnumerable<IntegerSetBatch> ReusedSource()
    {
        int[] first = [One, Two];
        int[] second = [Ten, Overwritten];
        ulong[] validity = [FirstValid];
        yield return new IntegerSetBatch(new IntegerBatch(first, null, null), new IntegerBatch(second, validity, null));
        await Task.Yield();

        first[FirstColumn] = One;
        first[SecondColumn] = Three;
        second[FirstColumn] = Ninety;
        second[SecondColumn] = Thirty;
        validity[FirstColumn] = BothValid;
        yield return new IntegerSetBatch(new IntegerBatch(first, null, null), new IntegerBatch(second, validity, null));
        await Task.Yield();

        Array.Fill(first, Overwritten);
        Array.Fill(second, Overwritten);
        validity[FirstColumn] = 0;
    }
}
