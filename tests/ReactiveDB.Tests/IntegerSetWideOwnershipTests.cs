// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks ownership of wide set-operation results and keys.</summary>
public sealed class IntegerSetWideOwnershipTests
{
    /// <summary>Second row value.</summary>
    private const int Two = 2;

    /// <summary>Third row value.</summary>
    private const int Three = 3;

    /// <summary>Fourth row value.</summary>
    private const int Four = 4;

    /// <summary>Fifth row value.</summary>
    private const int Five = 5;

    /// <summary>Sixth row value.</summary>
    private const int Six = 6;

    /// <summary>Seventh row value.</summary>
    private const int Seven = 7;

    /// <summary>Second column value corresponding to one.</summary>
    private const int Ten = 10;

    /// <summary>Second column value corresponding to two.</summary>
    private const int Twenty = 20;

    /// <summary>Second column value corresponding to three.</summary>
    private const int Thirty = 30;

    /// <summary>Second column value corresponding to four.</summary>
    private const int Forty = 40;

    /// <summary>Second column value corresponding to five.</summary>
    private const int Fifty = 50;

    /// <summary>Second column value corresponding to six.</summary>
    private const int Sixty = 60;

    /// <summary>Second column value corresponding to seven.</summary>
    private const int Seventy = 70;

    /// <summary>Value written into borrowed buffers after enumeration.</summary>
    private const int Overwritten = 99;

    /// <summary>Mask for the first two valid lanes.</summary>
    private const ulong FirstTwoValid = 3;

    /// <summary>Mask for three valid lanes.</summary>
    private const ulong ThreeValid = 7;

    /// <summary>Retained output remains stable when both source columns are reused.</summary>
    /// <param name="operation">Union operation under test.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(IntegerSetOperation.Union)]
    [Arguments(IntegerSetOperation.UnionAll)]
    public async Task RetainedResultsSurviveReusedColumns(IntegerSetOperation operation)
    {
        IntegerSetBatch[] right = [IntegerSetWideData.Pair((Two, null), (Five, Fifty))];
        var query = ReusedLeft().SetBatchesAsync(right.ToAsyncEnumerable(), operation, CancellationToken.None);
        var retained = new List<IntegerSetBatch>();
        await foreach (var batch in query)
        {
            retained.Add(batch);
        }

        (int? A, int? B)[] expected = operation == IntegerSetOperation.UnionAll
            ? [(1, Ten), (Two, null), (Three, Thirty), (Four, Forty), (Two, null), (Five, Fifty)]
            : [(1, Ten), (Two, null), (Three, Thirty), (Four, Forty), (Five, Fifty)];
        var second = await IntegerSetWideData.Read(query);
        var firstAfterSecond = await IntegerSetWideData.Read(retained.ToAsyncEnumerable());
        await Assert.That(second.AsSpan().SequenceEqual(expected)).IsTrue();
        await Assert.That(firstAfterSecond.AsSpan().SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Right-side keys and counts survive source buffer reuse before probing.</summary>
    /// <param name="operation">Intersection or difference operation under test.</param>
    /// <returns>Test completion.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The operation is not an intersection or difference.</exception>
    [Test]
    [Arguments(IntegerSetOperation.Intersect)]
    [Arguments(IntegerSetOperation.IntersectAll)]
    [Arguments(IntegerSetOperation.Except)]
    [Arguments(IntegerSetOperation.ExceptAll)]
    public async Task RightKeysSurviveReusedColumns(IntegerSetOperation operation)
    {
        IntegerSetBatch[] left = [IntegerSetWideData.Pair((1, Ten), (Two, Twenty), (Three, null), (Two, Twenty), (Four, Forty), (Six, Sixty))];
        var actual = await IntegerSetWideData.Read(left.ToAsyncEnumerable().SetBatchesAsync(ReusedRight(), operation, CancellationToken.None));
        (int? A, int? B)[] expected = operation switch
        {
            IntegerSetOperation.Intersect or IntegerSetOperation.IntersectAll => [(1, Ten), (Two, Twenty), (Three, null), (Four, Forty)],
            IntegerSetOperation.Except => [(Six, Sixty)],
            IntegerSetOperation.ExceptAll => [(Two, Twenty), (Six, Sixty)],
            _ => throw new ArgumentOutOfRangeException(nameof(operation)),
        };
        await Assert.That(actual.AsSpan().SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Yields two left batches backed by reused column buffers.</summary>
    /// <returns>Borrowed wide batches.</returns>
    private static async IAsyncEnumerable<IntegerSetBatch> ReusedLeft()
    {
        int[] first = [1, Two];
        int[] second = [Ten, Overwritten];
        ulong[] validity = [1];
        yield return new IntegerSetBatch(new IntegerBatch(first, null, null), new IntegerBatch(second, validity, null));
        await Task.Yield();

        first[0] = Three;
        first[1] = Four;
        second[0] = Thirty;
        second[1] = Forty;
        validity[0] = FirstTwoValid;
        yield return new IntegerSetBatch(new IntegerBatch(first, null, null), new IntegerBatch(second, validity, null));
        await Task.Yield();

        Array.Fill(first, Overwritten);
        Array.Fill(second, Overwritten);
        validity[0] = 0;
    }

    /// <summary>Yields two right batches backed by reused column buffers.</summary>
    /// <returns>Borrowed wide batches.</returns>
    private static async IAsyncEnumerable<IntegerSetBatch> ReusedRight()
    {
        int[] first = [1, Two, Three];
        int[] second = [Ten, Twenty, Overwritten];
        ulong[] validity = [FirstTwoValid];
        yield return new IntegerSetBatch(new IntegerBatch(first, null, null), new IntegerBatch(second, validity, null));
        await Task.Yield();

        first[0] = Four;
        first[1] = Five;
        first[2] = Seven;
        second[0] = Forty;
        second[1] = Fifty;
        second[2] = Seventy;
        validity[0] = ThreeValid;
        yield return new IntegerSetBatch(new IntegerBatch(first, null, null), new IntegerBatch(second, validity, null));
        await Task.Yield();

        Array.Fill(first, Overwritten);
        Array.Fill(second, Overwritten);
        validity[0] = 0;
    }
}
