// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks deferred enumeration and source disposal for distinct integer batches.</summary>
public sealed class IntegerSetDistinctLifetimeTests
{
    /// <summary>The index of the key column.</summary>
    private const int KeyColumn = 0;

    /// <summary>The key columns used by these tests.</summary>
    private static readonly int[] KeyColumns = [KeyColumn];

    /// <summary>Distinct reads only the first batch when its consumer stops early.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DistinctIsDeferredAndDisposesWithoutReadingAhead()
    {
        const int firstKey = 1;
        const int firstPayload = 10;
        const int secondKey = 2;
        const int secondPayload = 20;
        const int noReads = 0;
        const int oneRead = 1;
        var source = new TrackedSource(
        [
            IntegerSetWideData.Pair((firstKey, firstPayload)),
            IntegerSetWideData.Pair((secondKey, secondPayload)),
        ]);
        var query = source.Read().DistinctByBatchesAsync(KeyColumns, CancellationToken.None);

        await Assert.That(source.Opened).IsFalse();
        await Assert.That(source.Reads).IsEqualTo(noReads);

        await using (var cursor = query.GetAsyncEnumerator())
        {
            await Assert.That(source.Opened).IsFalse();
            await Assert.That(source.Reads).IsEqualTo(noReads);
            await Assert.That(await cursor.MoveNextAsync()).IsTrue();
            await Assert.That(cursor.Current.Count).IsEqualTo(oneRead);
            await Assert.That(source.Reads).IsEqualTo(oneRead);
            await Assert.That(source.Disposed).IsFalse();
        }

        await Assert.That(source.Reads).IsEqualTo(oneRead);
        await Assert.That(source.Disposed).IsTrue();
    }

    /// <summary>Source failures propagate after duplicate-only batches and dispose the source.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DistinctPropagatesFailureAfterDuplicateOnlyBatches()
    {
        const int key = 1;
        const int firstPayload = 10;
        const int secondPayload = 20;
        const int thirdPayload = 30;
        const int oneRead = 1;
        const int allReads = 3;
        var source = new TrackedSource(
        [
            IntegerSetWideData.Pair((key, firstPayload)),
            IntegerSetWideData.Pair((key, secondPayload)),
            IntegerSetWideData.Pair((key, thirdPayload)),
        ]) { Fail = true };

        await using var cursor = source.Read().DistinctByBatchesAsync(KeyColumns, CancellationToken.None).GetAsyncEnumerator();
        await Assert.That(await cursor.MoveNextAsync()).IsTrue();
        await Assert.That(source.Reads).IsEqualTo(oneRead);
        await Assert.That(async () => await cursor.MoveNextAsync()).Throws<InvalidOperationException>();
        await Assert.That(source.Reads).IsEqualTo(allReads);
        await Assert.That(source.Disposed).IsTrue();
    }

    /// <summary>Tracks batch reads and disposal of an asynchronous source.</summary>
    /// <param name="batches">The batches to yield.</param>
    private sealed class TrackedSource(IntegerSetBatch[] batches)
    {
        /// <summary>Gets the number of batches yielded.</summary>
        public int Reads { get; private set; }

        /// <summary>Gets a value indicating whether enumeration started.</summary>
        public bool Opened { get; private set; }

        /// <summary>Gets a value indicating whether the source was disposed.</summary>
        public bool Disposed { get; private set; }

        /// <summary>Gets a value indicating whether the source fails after its batches.</summary>
        public bool Fail { get; init; }

        /// <summary>Yields batches and records source disposal.</summary>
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
