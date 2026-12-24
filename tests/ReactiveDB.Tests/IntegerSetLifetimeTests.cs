// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks source ordering, deferred work and disposal for integer batch sets.</summary>
public sealed class IntegerSetLifetimeTests
{
    /// <summary>Union yields a nonempty left batch before opening the right source.</summary>
    /// <param name="operation">Streaming union operation.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(IntegerSetOperation.Union)]
    [Arguments(IntegerSetOperation.UnionAll)]
    public async Task UnionStreamsLeftAndDisposesOnBreak(IntegerSetOperation operation)
    {
        const int secondValue = 2;
        const int rightValue = 3;
        const int firstNonemptyRead = 2;
        var left = new TrackedSource([default, IntegerSetData.Batch(1, null), IntegerSetData.Batch(secondValue)]);
        var right = new TrackedSource([IntegerSetData.Batch(rightValue)]);
        await using (var cursor = left.Read().SetBatchesAsync(right.Read(), operation, CancellationToken.None).GetAsyncEnumerator())
        {
            await Assert.That(await cursor.MoveNextAsync()).IsTrue();
            await Assert.That(cursor.Current.Count).IsGreaterThan(0);
            await Assert.That(left.Reads).IsEqualTo(firstNonemptyRead);
            await Assert.That(right.Reads).IsEqualTo(0);
            await Assert.That(right.Opened).IsFalse();
        }

        await Assert.That(left.Disposed).IsTrue();
        await Assert.That(right.Opened).IsFalse();
    }

    /// <summary>Intersection fully consumes and disposes the right source before reading left.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task IntersectAllBuildsRightBeforeReadingLeft()
    {
        var right = new TrackedSource([IntegerSetData.Batch(1), IntegerSetData.Batch(1, null)]);
        var left = new TrackedSource([IntegerSetData.Batch(1, null)]) { BeforeRead = CheckRight };

        await using (var cursor = left.Read().SetBatchesAsync(right.Read(), IntegerSetOperation.IntersectAll, CancellationToken.None).GetAsyncEnumerator())
        {
            await Assert.That(await cursor.MoveNextAsync()).IsTrue();
            await Assert.That(cursor.Current.Count).IsGreaterThan(0);
        }

        await Assert.That(left.Reads).IsEqualTo(1);
        await Assert.That(left.Disposed).IsTrue();

        async Task CheckRight()
        {
            const int rightBatchCount = 2;
            await Assert.That(right.Reads).IsEqualTo(rightBatchCount);
            await Assert.That(right.Disposed).IsTrue();
        }
    }

    /// <summary>Failures from either input propagate and release all opened sources.</summary>
    /// <param name="operation">Set operation.</param>
    /// <param name="failLeft">Whether the left source fails.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(IntegerSetOperation.Union, true)]
    [Arguments(IntegerSetOperation.Union, false)]
    [Arguments(IntegerSetOperation.UnionAll, true)]
    [Arguments(IntegerSetOperation.UnionAll, false)]
    [Arguments(IntegerSetOperation.IntersectAll, true)]
    [Arguments(IntegerSetOperation.IntersectAll, false)]
    public async Task SourceFailuresPropagate(IntegerSetOperation operation, bool failLeft)
    {
        var left = new TrackedSource([IntegerSetData.Batch(1)]) { Fail = failLeft };
        var right = new TrackedSource([IntegerSetData.Batch(1)]) { Fail = !failLeft };
        await Assert.That(async () => await IntegerSetData.Read(left.Read().SetBatchesAsync(right.Read(), operation, CancellationToken.None)))
            .Throws<InvalidOperationException>();
        await Assert.That(left.Opened && !left.Disposed).IsFalse();
        await Assert.That(right.Opened && !right.Disposed).IsFalse();
    }

    /// <summary>Tracks reads and source lifetime without prefetching.</summary>
    /// <param name="batches">Batches to yield.</param>
    private sealed class TrackedSource(IntegerBatch[] batches)
    {
        /// <summary>Gets the number of batches requested.</summary>
        public int Reads { get; private set; }

        /// <summary>Gets a value indicating whether enumeration started.</summary>
        public bool Opened { get; private set; }

        /// <summary>Gets a value indicating whether enumeration ended.</summary>
        public bool Disposed { get; private set; }

        /// <summary>Gets a value indicating whether to throw after the supplied batches.</summary>
        public bool Fail { get; init; }

        /// <summary>Gets an optional check performed before each batch read.</summary>
        public Func<Task>? BeforeRead { get; init; }

        /// <summary>Enumerates tracked batches and records disposal even after failure.</summary>
        /// <returns>Tracked source batches.</returns>
        /// <exception cref="InvalidOperationException">The source is configured to fail after its batches.</exception>
        public async IAsyncEnumerable<IntegerBatch> Read()
        {
            Opened = true;
            try
            {
                foreach (var batch in batches)
                {
                    if (BeforeRead is { } check)
                    {
                        await check();
                    }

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
