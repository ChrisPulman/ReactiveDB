// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using TUnit.Assertions;
using TUnit.Core;

namespace ReactiveDB.Tests;

/// <summary>Deterministic cancellation at join processing boundaries.</summary>
public class JoinCancellationTests
{
    /// <summary>Distinct candidate value.</summary>
    private const int Candidate = 2;

    /// <summary>First value of an unsorted build.</summary>
    private const int First = 3;

    /// <summary>Last value of an unsorted build.</summary>
    private const int Last = 4;

    /// <summary>Peak value of an unsorted build.</summary>
    private const int Peak = 5;

    /// <summary>Input length substantially larger than the cancellation threshold.</summary>
    private const int InputCount = 10_000;

    /// <summary>Number of processed rows before requesting cancellation.</summary>
    private const int CancelAfter = 100;

    /// <summary>Cancellation during the final build row cannot silently complete an empty join.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task FinalBuildRow()
    {
        using var token = new CancellationTokenSource();
        var rows = AsyncEnumerable.Empty<int>().InnerHashJoin(
            Rows(1),
            static x => x,
            x =>
            {
                token.Cancel();
                return x;
            },
            static (x, y) => x + y,
            null,
            token.Token);
        await Assert.That(async () => await rows.ToArrayAsync()).Throws<OperationCanceledException>();
    }

    /// <summary>Duplicate fanout observes cancellation between results.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task DuplicateFanout()
    {
        using var token = new CancellationTokenSource();
        var rows = Rows(1).InnerHashJoin(Rows(1, 1, 1), static x => x, static x => x, static (x, y) => x + y, null, token.Token);
        await using var cursor = rows.GetAsyncEnumerator();
        await Assert.That(await cursor.MoveNextAsync()).IsTrue();
        await token.CancelAsync();
        await Assert.That(async () => await cursor.MoveNextAsync()).Throws<OperationCanceledException>();
    }

    /// <summary>Both synchronous and asynchronous predicates observe cancellation before projecting.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task LateralPredicates()
    {
        using var token = new CancellationTokenSource();
        var rows = Rows(1).LateralJoin(
            static (_, _) => Rows(Candidate),
            (_, _) =>
            {
                token.Cancel();
                return false;
            },
            (static (x, y) => x + y, static x => x),
            token.Token);
        await Assert.That(async () => await rows.ToArrayAsync()).Throws<OperationCanceledException>();
        using var second = new CancellationTokenSource();
        var asyncRows = Rows(1).LateralJoin(
            static (_, _) => Rows(Candidate),
            async (_, _, _) =>
            {
                await second.CancelAsync();
                return true;
            },
            (static (x, y) => x + y, (Func<int, int>?)null),
            second.Token);
        await Assert.That(async () => await asyncRows.ToArrayAsync()).Throws<OperationCanceledException>();
    }

    /// <summary>A dependent stream may cancel when it finishes without a match.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task EmptyDependentStream()
    {
        using var token = new CancellationTokenSource();
        var rows = Rows(1).LateralJoin((_, _) => CancelAtEnd(token), static (_, _) => true, (static (x, y) => x + y, static x => x), token.Token);
        await Assert.That(async () => await rows.ToArrayAsync()).Throws<OperationCanceledException>();
    }

    /// <summary>Positional joins check cancellation after advancing the second stream.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task PositionalSecondStream()
    {
        using var token = new CancellationTokenSource();
        var rows = Rows(1).PositionalJoin(CancelAtEnd(token), (static (x, y) => x + y, static x => x, static x => x), token.Token);
        await Assert.That(async () => await rows.ToArrayAsync()).Throws<OperationCanceledException>();
    }

    /// <summary>Sorting cancellation remains an operation cancellation exception.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task OrderedBuild()
    {
        using var token = new CancellationTokenSource();
        var comparisons = 0;
        var comparer = Comparer<int>.Create((x, y) =>
        {
            comparisons++;
            if (comparisons == First)
            {
                token.Cancel();
            }

            return x.CompareTo(y);
        });
        var rows = Rows(1).AsOfJoin(
            Rows(First, 1, Candidate, Peak, Last),
            static x => (0, x),
            static x => (0, x),
            AsOfMatch.AtOrAfter,
            (static (x, y) => x + y, (Func<int, int>?)null, (Func<int, int>?)null),
            (null, comparer),
            token.Token);
        await Assert.That(async () => await rows.ToArrayAsync()).Throws<OperationCanceledException>();
    }

    /// <summary>No-match probes and large builds stop without needing an output row.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task NoMatchAndLargeBuild()
    {
        using var build = new CancellationTokenSource();
        var count = 0;
        var rows = Rows(1).InnerHashJoin(
            Enumerable.Range(0, InputCount).ToAsyncEnumerable(),
            static x => x,
            x =>
            {
                count++;
                if (count == CancelAfter)
                {
                    build.Cancel();
                }

                return x;
            },
            static (x, y) => x + y,
            null,
            build.Token);
        await Assert.That(async () => await rows.ToArrayAsync()).Throws<OperationCanceledException>();
        await Assert.That(count).IsEqualTo(CancelAfter);
        using var probe = new CancellationTokenSource();
        count = 0;
        var misses = Enumerable.Range(0, InputCount).ToAsyncEnumerable().SemiJoin(
            Rows(-1),
            x =>
            {
                count++;
                if (count == CancelAfter)
                {
                    probe.Cancel();
                }

                return x;
            },
            static x => x,
            null,
            probe.Token);
        await Assert.That(async () => await misses.ToArrayAsync()).Throws<OperationCanceledException>();
        await Assert.That(count).IsEqualTo(CancelAfter);
    }

    /// <summary>Sorting failures retain their original failure classification when no cancellation was requested.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task OrderedComparisonFailure()
    {
        var comparisons = 0;
        var comparer = Comparer<int>.Create((x, y) =>
        {
            comparisons++;
            return comparisons == First ? throw new ArgumentException("comparison failed") : x.CompareTo(y);
        });
        var rows = Rows(1).AsOfJoin(
            Rows(First, 1, Candidate, Peak, Last),
            static x => (0, x),
            static x => (0, x),
            AsOfMatch.AtOrAfter,
            (static (x, y) => x + y, (Func<int, int>?)null, (Func<int, int>?)null),
            (null, comparer),
            CancellationToken.None);
        await Assert.That(async () => await rows.ToArrayAsync()).Throws<InvalidOperationException>();
    }

    /// <summary>Emits synchronously completing rows without interpreting cancellation.</summary>
    /// <param name="values">Input rows.</param>
    /// <returns>The stream.</returns>
    private static async IAsyncEnumerable<int> Rows(params int[] values)
    {
        await Task.CompletedTask;
        foreach (var value in values)
        {
            yield return value;
        }
    }

    /// <summary>Cancels on completion without yielding a row.</summary>
    /// <param name="token">Cancellation source.</param>
    /// <returns>The empty stream.</returns>
    private static async IAsyncEnumerable<int> CancelAtEnd(CancellationTokenSource token)
    {
        await Task.CompletedTask;
        await token.CancelAsync();
        yield break;
    }
}
