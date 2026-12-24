// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks argument validation for multi-column integer batch set operations.</summary>
public sealed class IntegerSetWideGuardTests
{
    /// <summary>An undefined negative operation value.</summary>
    private const int InvalidNegativeOperation = -1;

    /// <summary>An undefined large operation value.</summary>
    private const int InvalidLargeOperation = int.MaxValue;

    /// <summary>A value for the first column.</summary>
    private const int FirstValue = 11;

    /// <summary>A value for the second column.</summary>
    private const int SecondValue = 22;

    /// <summary>Rejects a null left operand before enumeration begins.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task SetBatchesAsync_NullLeft_ThrowsImmediately()
    {
        IAsyncEnumerable<IntegerSetBatch> left = null!;
        var right = AsyncEnumerable.Empty<IntegerSetBatch>();

        await Assert.That(() => left.SetBatchesAsync(right, IntegerSetOperation.Union, CancellationToken.None)).Throws<ArgumentNullException>();
    }

    /// <summary>Rejects a null right operand before enumeration begins.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task SetBatchesAsync_NullRight_ThrowsImmediately()
    {
        var left = AsyncEnumerable.Empty<IntegerSetBatch>();
        IAsyncEnumerable<IntegerSetBatch> right = null!;

        await Assert.That(() => left.SetBatchesAsync(right, IntegerSetOperation.Union, CancellationToken.None)).Throws<ArgumentNullException>();
    }

    /// <summary>Rejects undefined operations before enumeration begins.</summary>
    /// <param name="operation">An undefined operation value.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments(InvalidNegativeOperation)]
    [Arguments(InvalidLargeOperation)]
    public async Task SetBatchesAsync_InvalidOperation_ThrowsImmediately(int operation)
    {
        var left = AsyncEnumerable.Empty<IntegerSetBatch>();
        var right = AsyncEnumerable.Empty<IntegerSetBatch>();

        await Assert.That(() => left.SetBatchesAsync(right, (IntegerSetOperation)operation, CancellationToken.None)).Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>Rejects a null batch during enumeration on either input.</summary>
    /// <param name="invalidLeft">Whether the invalid batch is on the left.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task SetBatchesAsync_NullBatch_ThrowsDuringEnumeration(bool invalidLeft)
    {
        IntegerSetBatch[] invalid = [null!];
        IntegerSetBatch[] valid = [OneColumn()];
        var left = (invalidLeft ? invalid : valid).ToAsyncEnumerable();
        var right = (invalidLeft ? valid : invalid).ToAsyncEnumerable();
        var result = left.SetBatchesAsync(right, IntegerSetOperation.Union, CancellationToken.None);

        await Assert.That(async () => await Drain(result)).Throws<ArgumentException>();
    }

    /// <summary>Rejects different widths across inputs, including empty batches that carry schemas.</summary>
    /// <param name="empty">Whether the schema batches have no rows.</param>
    /// <param name="wideLeft">Whether the two-column batch is on the left.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments(false, false)]
    [Arguments(false, true)]
    [Arguments(true, false)]
    [Arguments(true, true)]
    public async Task SetBatchesAsync_DifferentInputWidths_ThrowsDuringEnumeration(bool empty, bool wideLeft)
    {
        IntegerSetBatch[] narrow = [OneColumn(empty)];
        IntegerSetBatch[] wide = [TwoColumns(empty)];
        var left = (wideLeft ? wide : narrow).ToAsyncEnumerable();
        var right = (wideLeft ? narrow : wide).ToAsyncEnumerable();
        var result = left.SetBatchesAsync(right, IntegerSetOperation.Union, CancellationToken.None);

        await Assert.That(async () => await Drain(result)).Throws<ArgumentException>();
    }

    /// <summary>Rejects a width change within either stream, including zero-row schema batches.</summary>
    /// <param name="empty">Whether the schema batches have no rows.</param>
    /// <param name="invalidLeft">Whether the width change is on the left.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments(false, false)]
    [Arguments(false, true)]
    [Arguments(true, false)]
    [Arguments(true, true)]
    public async Task SetBatchesAsync_ChangingStreamWidth_ThrowsDuringEnumeration(bool empty, bool invalidLeft)
    {
        IntegerSetBatch[] invalid = [OneColumn(empty), TwoColumns(empty)];
        IntegerSetBatch[] valid = [OneColumn(empty)];
        var left = (invalidLeft ? invalid : valid).ToAsyncEnumerable();
        var right = (invalidLeft ? valid : invalid).ToAsyncEnumerable();
        var result = left.SetBatchesAsync(right, IntegerSetOperation.Union, CancellationToken.None);

        await Assert.That(async () => await Drain(result)).Throws<ArgumentException>();
    }

    /// <summary>Creates a one-column batch, optionally without rows.</summary>
    /// <param name="empty">Whether to create an empty batch.</param>
    /// <returns>The one-column batch.</returns>
    private static IntegerSetBatch OneColumn(bool empty = false) =>
        new(empty ? IntegerSetData.Batch() : IntegerSetData.Batch(FirstValue));

    /// <summary>Creates a two-column batch, optionally without rows.</summary>
    /// <param name="empty">Whether to create an empty batch.</param>
    /// <returns>The two-column batch.</returns>
    private static IntegerSetBatch TwoColumns(bool empty = false) =>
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
