// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks argument and schema validation for integer distinct operators.</summary>
public sealed class IntegerSetDistinctGuardTests
{
    /// <summary>The first valid column ordinal.</summary>
    private const int FirstColumn = 0;

    /// <summary>The first invalid ordinal in a one-column batch.</summary>
    private const int MissingColumn = 1;

    /// <summary>A negative column ordinal.</summary>
    private const int NegativeColumn = -1;

    /// <summary>A value in the first column.</summary>
    private const int FirstValue = 11;

    /// <summary>A value in the second column.</summary>
    private const int SecondValue = 22;

    /// <summary>Rejects a null single-column source before enumeration.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task DistinctBatchesAsync_NullIntegerSource_ThrowsImmediately()
    {
        IAsyncEnumerable<IntegerBatch> source = null!;

        await Assert.That(() => source.DistinctBatchesAsync(CancellationToken.None)).Throws<ArgumentNullException>();
    }

    /// <summary>Rejects a null multi-column source before enumeration.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task DistinctBatchesAsync_NullSetSource_ThrowsImmediately()
    {
        IAsyncEnumerable<IntegerSetBatch> source = null!;

        await Assert.That(() => source.DistinctBatchesAsync(CancellationToken.None)).Throws<ArgumentNullException>();
    }

    /// <summary>Rejects a null keyed source before enumeration.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task DistinctByBatchesAsync_NullSource_ThrowsImmediately()
    {
        IAsyncEnumerable<IntegerSetBatch> source = null!;
        int[] keys = [FirstColumn];

        await Assert.That(() => source.DistinctByBatchesAsync(keys, CancellationToken.None)).Throws<ArgumentNullException>();
    }

    /// <summary>Rejects an empty key list before enumeration.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task DistinctByBatchesAsync_EmptyKeys_ThrowsImmediately()
    {
        var source = AsyncEnumerable.Empty<IntegerSetBatch>();

        await Assert.That(() => source.DistinctByBatchesAsync(ReadOnlyMemory<int>.Empty, CancellationToken.None)).Throws<ArgumentException>();
    }

    /// <summary>Rejects a negative key ordinal before enumeration.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task DistinctByBatchesAsync_NegativeKey_ThrowsImmediately()
    {
        var source = AsyncEnumerable.Empty<IntegerSetBatch>();
        int[] keys = [FirstColumn, NegativeColumn];

        await Assert.That(() => source.DistinctByBatchesAsync(keys, CancellationToken.None)).Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>Rejects an out-of-range key as soon as the first batch reveals the schema.</summary>
    /// <param name="empty">Whether the schema batch has no rows.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task DistinctByBatchesAsync_KeyOutsideFirstBatch_ThrowsOnFirstMove(bool empty)
    {
        IntegerSetBatch[] batches = [OneColumn(empty)];
        int[] keys = [MissingColumn];
        var result = batches.ToAsyncEnumerable().DistinctByBatchesAsync(keys, CancellationToken.None);
        await using var enumerator = result.GetAsyncEnumerator();

        await Assert.That(async () => await enumerator.MoveNextAsync()).Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>Rejects schema width changes in whole-row distinct, even for empty batches.</summary>
    /// <param name="empty">Whether the schema batches have no rows.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task DistinctBatchesAsync_ChangingWidth_ThrowsDuringEnumeration(bool empty)
    {
        IntegerSetBatch[] batches = [OneColumn(empty), TwoColumns(empty)];
        var result = batches.ToAsyncEnumerable().DistinctBatchesAsync(CancellationToken.None);

        await Assert.That(async () => await Drain(result)).Throws<ArgumentException>();
    }

    /// <summary>Rejects schema width changes in keyed distinct, even when the key remains valid.</summary>
    /// <param name="empty">Whether the schema batches have no rows.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task DistinctByBatchesAsync_ChangingWidth_ThrowsDuringEnumeration(bool empty)
    {
        IntegerSetBatch[] batches = [OneColumn(empty), TwoColumns(empty)];
        int[] keys = [FirstColumn];
        var result = batches.ToAsyncEnumerable().DistinctByBatchesAsync(keys, CancellationToken.None);

        await Assert.That(async () => await Drain(result)).Throws<ArgumentException>();
    }

    /// <summary>Creates a one-column schema, optionally without rows.</summary>
    /// <param name="empty">Whether to create an empty batch.</param>
    /// <returns>The one-column batch.</returns>
    private static IntegerSetBatch OneColumn(bool empty) =>
        new(empty ? IntegerSetData.Batch() : IntegerSetData.Batch(FirstValue));

    /// <summary>Creates a two-column schema, optionally without rows.</summary>
    /// <param name="empty">Whether to create an empty batch.</param>
    /// <returns>The two-column batch.</returns>
    private static IntegerSetBatch TwoColumns(bool empty) =>
        new(empty ? IntegerSetData.Batch() : IntegerSetData.Batch(FirstValue), empty ? IntegerSetData.Batch() : IntegerSetData.Batch(SecondValue));

    /// <summary>Enumerates every result batch to trigger deferred validation.</summary>
    /// <param name="batches">The result sequence.</param>
    /// <returns>The enumeration task.</returns>
    private static async Task Drain(IAsyncEnumerable<IntegerSetBatch> batches)
    {
        await foreach (var batch in batches)
        {
            _ = batch;
        }
    }
}
