// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks cancellation throughout integer hash join enumeration.</summary>
public sealed class IntegerJoinCancellationTests
{
    /// <summary>Output size that exposes each match as a separate suspension point.</summary>
    private const int BatchSize = 1;

    /// <summary>Repeated key used by both join inputs.</summary>
    private const int Key = 7;

    /// <summary>One matching input key shared by cancellation cases.</summary>
    private static readonly int[] SingleKey = [Key];

    /// <summary>Duplicate build keys used to suspend within one probe or tail.</summary>
    private static readonly int[] DuplicateKeys = [Key, Key, Key];

    /// <summary>Cancellation while reading the build input prevents probing.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CancellationDuringBuildStopsEnumeration()
    {
        using var cancellation = new CancellationTokenSource();
        var probed = false;
        var left = Observe();
        var right = CancelDuringBuild();

        await Assert.That(async () => await left.JoinIntegersAsync(right, IntegerJoinKind.Inner, BatchSize, cancellation.Token).ToArrayAsync()).Throws<OperationCanceledException>();
        await Assert.That(probed).IsFalse();

        async IAsyncEnumerable<IntegerBatch> Observe()
        {
            await Task.CompletedTask;
            probed = true;
            yield return new IntegerBatch(SingleKey, null, null);
        }

        async IAsyncEnumerable<IntegerBatch> CancelDuringBuild()
        {
            await Task.CompletedTask;
            yield return new IntegerBatch(SingleKey, null, null);
            await cancellation.CancelAsync();
            yield return new IntegerBatch(SingleKey, null, null);
        }
    }

    /// <summary>Cancellation interrupts duplicate matches within one probe lane.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CancellationDuringDuplicateProbeStopsEnumeration()
    {
        using var cancellation = new CancellationTokenSource();
        var left = IntegerJoinFixture.Stream(new IntegerBatch(SingleKey, null, null));
        var right = IntegerJoinFixture.Stream(new IntegerBatch(DuplicateKeys, null, null));
        await using var iterator = left.JoinIntegersAsync(right, IntegerJoinKind.Inner, BatchSize, cancellation.Token).GetAsyncEnumerator();

        await Assert.That(await iterator.MoveNextAsync()).IsTrue();
        await Assert.That(iterator.Current.Length).IsEqualTo(BatchSize);
        await cancellation.CancelAsync();
        await Assert.That(async () => await iterator.MoveNextAsync()).Throws<OperationCanceledException>();
    }

    /// <summary>Cancellation interrupts draining unmatched build rows in a full join.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CancellationDuringUnmatchedRightTailStopsEnumeration()
    {
        using var cancellation = new CancellationTokenSource();
        var left = IntegerJoinFixture.Stream();
        var right = IntegerJoinFixture.Stream(new IntegerBatch(DuplicateKeys, null, null));
        await using var iterator = left.JoinIntegersAsync(right, IntegerJoinKind.Full, BatchSize, cancellation.Token).GetAsyncEnumerator();

        await Assert.That(await iterator.MoveNextAsync()).IsTrue();
        await Assert.That(iterator.Current.Length).IsEqualTo(BatchSize);
        await cancellation.CancelAsync();
        await Assert.That(async () => await iterator.MoveNextAsync()).Throws<OperationCanceledException>();
    }

    /// <summary>A pre-cancelled join does not start either input.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CancellationBeforeStartSkipsBothInputs()
    {
        using var cancellation = new CancellationTokenSource();
        var started = false;
        await cancellation.CancelAsync();
        var input = Observe();

        await Assert.That(async () => await input.JoinIntegersAsync(input, IntegerJoinKind.Full, BatchSize, cancellation.Token).ToArrayAsync()).Throws<OperationCanceledException>();
        await Assert.That(started).IsFalse();

        async IAsyncEnumerable<IntegerBatch> Observe()
        {
            await Task.CompletedTask;
            started = true;
            yield return new IntegerBatch(SingleKey, null, null);
        }
    }

    /// <summary>Early disposal during the unmatched tail releases linked cancellation state.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task StopsAfterFirstUnmatchedRow()
    {
        using var operation = new CancellationTokenSource();
        using var consumer = new CancellationTokenSource();
        var right = IntegerJoinFixture.Stream(new IntegerBatch(DuplicateKeys, null, null));
        var stream = IntegerJoinFixture.Stream().JoinIntegersAsync(right, IntegerJoinKind.Right, BatchSize, operation.Token);
        await using var iterator = stream.GetAsyncEnumerator(consumer.Token);
        await Assert.That(await iterator.MoveNextAsync()).IsTrue();
        await Assert.That(iterator.Current.Span[0]).IsEqualTo(new(null, 0));
    }

    /// <summary>Both key column formats reject a missing validity word.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsTruncatedValidity()
    {
        await Assert.That(static () => new IntegerBatch(SingleKey, ReadOnlyMemory<ulong>.Empty, null)).Throws<ArgumentException>();
        await Assert.That(static () => VectorColumns.Flat<int>(SingleKey, ReadOnlyMemory<ulong>.Empty)).Throws<ArgumentException>();
    }
}
