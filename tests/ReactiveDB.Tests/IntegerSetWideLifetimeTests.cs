// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks deferred enumeration and disposal for wide integer sets.</summary>
public sealed class IntegerSetWideLifetimeTests
{
    /// <summary>Union streams the left input and disposes it when enumeration stops early.</summary>
    /// <param name="operation">The streaming union operation.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(IntegerSetOperation.Union)]
    [Arguments(IntegerSetOperation.UnionAll)]
    public async Task UnionStreamsLeftAndDisposesOnBreak(IntegerSetOperation operation)
    {
        const int firstValue = 1;
        const int secondValue = 2;
        const int rightValue = 3;
        const int oneRead = 1;
        const int noReads = 0;
        var left = new TrackedSource([IntegerSetWideData.Pair((firstValue, null)), IntegerSetWideData.Pair((secondValue, secondValue))]);
        var right = new TrackedSource([IntegerSetWideData.Pair((rightValue, rightValue))]);

        await using (var cursor = left.Read().SetBatchesAsync(right.Read(), operation, CancellationToken.None).GetAsyncEnumerator())
        {
            await Assert.That(await cursor.MoveNextAsync()).IsTrue();
            await Assert.That(left.Reads).IsEqualTo(oneRead);
            await Assert.That(right.Reads).IsEqualTo(noReads);
            await Assert.That(right.Opened).IsFalse();
        }

        await Assert.That(left.Disposed).IsTrue();
        await Assert.That(right.Opened).IsFalse();
        await Assert.That(right.Disposed).IsFalse();
    }

    /// <summary>Failure while indexing the right input disposes it without opening the left input.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ExceptDisposesRightWhenIndexingFails()
    {
        const int value = 1;
        const int oneRead = 1;
        const int noReads = 0;
        var left = new TrackedSource([IntegerSetWideData.Pair((value, null))]);
        var right = new TrackedSource([IntegerSetWideData.Pair((value, null))]) { Fail = true };

        await Assert.That(async () =>
        {
            await foreach (var batch in left.Read().SetBatchesAsync(right.Read(), IntegerSetOperation.Except, CancellationToken.None))
            {
                _ = batch;
            }
        }).Throws<InvalidOperationException>();

        await Assert.That(right.Reads).IsEqualTo(oneRead);
        await Assert.That(right.Opened).IsTrue();
        await Assert.That(right.Disposed).IsTrue();
        await Assert.That(left.Reads).IsEqualTo(noReads);
        await Assert.That(left.Opened).IsFalse();
    }

    /// <summary>Tracks batch enumeration and source disposal.</summary>
    /// <param name="batches">The batches to yield.</param>
    private sealed class TrackedSource(IntegerSetBatch[] batches)
    {
        /// <summary>Gets the number of batches yielded.</summary>
        public int Reads { get; private set; }

        /// <summary>Gets a value indicating whether enumeration started.</summary>
        public bool Opened { get; private set; }

        /// <summary>Gets a value indicating whether enumeration ended.</summary>
        public bool Disposed { get; private set; }

        /// <summary>Gets a value indicating whether enumeration fails after the batches.</summary>
        public bool Fail { get; init; }

        /// <summary>Yields the configured batches and records disposal.</summary>
        /// <returns>The tracked batch sequence.</returns>
        /// <exception cref="InvalidOperationException">The source is configured to fail.</exception>
        public async IAsyncEnumerable<IntegerSetBatch> Read()
        {
            Opened = true;
            try
            {
                foreach (var batch in batches)
                {
                    await Task.CompletedTask;
                    Reads++;
                    yield return batch;
                }

                if (Fail)
                {
                    throw new InvalidOperationException("Source failure.");
                }
            }
            finally
            {
                Disposed = true;
            }
        }
    }
}
