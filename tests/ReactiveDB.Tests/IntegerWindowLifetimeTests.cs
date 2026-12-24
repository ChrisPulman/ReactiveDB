// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks asynchronous integer window enumeration lifetime.</summary>
public sealed class IntegerWindowLifetimeTests
{
    /// <summary>Number of following rows in the bounded lookahead fixture.</summary>
    private const int Following = 2;

    /// <summary>Number of input rows in the partial-read fixture.</summary>
    private const int SourceRows = 10;

    /// <summary>Rows required for the first result.</summary>
    private const int FirstBuffered = 3;

    /// <summary>Rows required for the second result.</summary>
    private const int SecondBuffered = 4;

    /// <summary>Sum of the first window.</summary>
    private const long FirstSum = 6;

    /// <summary>Sum of the second window.</summary>
    private const long SecondSum = 10;

    /// <summary>Creates no enumerator until consumption and never reads past the following bound.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ColdAndBoundedLookaheadWithEarlyDispose()
    {
        var source = new TrackedSource(SourceRows, null);
        var windows = source.Batches().WindowsAsync(1, Following, CancellationToken.None);
        await Assert.That(source.Enumerations).IsEqualTo(0);
        await using (var cursor = windows.GetAsyncEnumerator())
        {
            await Assert.That(source.Enumerations).IsEqualTo(0);
            await Assert.That(await cursor.MoveNextAsync()).IsTrue();
            await Assert.That(source.Produced).IsEqualTo(FirstBuffered);
            await Assert.That(cursor.Current.RowCount).IsEqualTo(FirstBuffered);
            await Assert.That(cursor.Current.Sum).IsEqualTo(FirstSum);
            await Assert.That(await cursor.MoveNextAsync()).IsTrue();
            await Assert.That(source.Produced).IsEqualTo(SecondBuffered);
            await Assert.That(cursor.Current.RowCount).IsEqualTo(SecondBuffered);
            await Assert.That(cursor.Current.Sum).IsEqualTo(SecondSum);
        }

        await Assert.That(source.Disposals).IsEqualTo(1);
        await Assert.That(source.Produced).IsEqualTo(SecondBuffered);
    }

    /// <summary>Each enumeration reacquires and disposes its source independently.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReenumerationIsCold()
    {
        var source = new TrackedSource(FirstBuffered, null);
        var windows = source.Batches().WindowsAsync(0, 0, CancellationToken.None);
        var first = await windows.ToArrayAsync();
        var second = await windows.ToArrayAsync();
        await Assert.That(first.Length).IsEqualTo(FirstBuffered);
        await Assert.That(second.Length).IsEqualTo(FirstBuffered);
        await Assert.That(first[0].Sum).IsEqualTo(1L);
        await Assert.That(second[0].Sum).IsEqualTo(1L);
        await Assert.That(source.Enumerations).IsEqualTo(Following);
        await Assert.That(source.Disposals).IsEqualTo(Following);
        await Assert.That(source.Produced).IsEqualTo(FirstBuffered * Following);
    }

    /// <summary>Propagates the original source failure and disposes its enumerator.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SourceFailureIsPreserved()
    {
        var failure = new InvalidOperationException("source failure");
        var source = new TrackedSource(Following, failure);
        var windows = source.Batches().WindowsAsync(0, 1, CancellationToken.None);
        await using (var cursor = windows.GetAsyncEnumerator())
        {
            await Assert.That(await cursor.MoveNextAsync()).IsTrue();
            var thrown = await Assert.That(async () => await cursor.MoveNextAsync()).Throws<InvalidOperationException>();
            await Assert.That(thrown).IsSameReferenceAs(failure);
        }

        await Assert.That(source.Produced).IsEqualTo(Following);
        await Assert.That(source.Disposals).IsEqualTo(1);
    }

    /// <summary>Tracks starts, yielded singleton batches and enumerator disposal.</summary>
    /// <param name="count">Number of values to yield.</param>
    /// <param name="failure">Optional failure after the last value.</param>
    private sealed class TrackedSource(int count, Exception? failure)
    {
        /// <summary>Gets the number of enumerations started.</summary>
        internal int Enumerations { get; private set; }

        /// <summary>Gets the total number of batches yielded.</summary>
        internal int Produced { get; private set; }

        /// <summary>Gets the number of completed source enumerators.</summary>
        internal int Disposals { get; private set; }

        /// <summary>Produces one integer per asynchronously yielded batch.</summary>
        /// <returns>Cold batch sequence.</returns>
        internal async IAsyncEnumerable<IntegerBatch> Batches()
        {
            Enumerations++;
            try
            {
                for (var index = 0; index < count; index++)
                {
                    await Task.Yield();
                    int[] values = [index + 1];
                    Produced++;
                    yield return new IntegerBatch(values, null, null);
                }

                if (failure is not null)
                {
                    throw failure;
                }
            }
            finally
            {
                Disposals++;
            }
        }
    }
}
