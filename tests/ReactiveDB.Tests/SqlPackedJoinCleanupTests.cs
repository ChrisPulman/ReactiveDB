// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using Row = System.Collections.Generic.IReadOnlyDictionary<string, object?>;

namespace ReactiveDB.Tests;

/// <summary>Checks packed join ownership when asynchronous inputs and readers close early.</summary>
public sealed class SqlPackedJoinCleanupTests
{
    /// <summary>Memory available to the join.</summary>
    private const int Budget = 65_536;

    /// <summary>An asynchronously disposed build source releases its resources on completion and failure.</summary>
    /// <param name="keyed">Whether to join by equality.</param>
    /// <param name="fail">Whether the build source fails after its first row.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(true, false)]
    [Arguments(true, true)]
    [Arguments(false, false)]
    [Arguments(false, true)]
    public async Task BuildInputDisposesAsynchronously(bool keyed, bool fail)
    {
        var closed = false;
        using var account = new SqlQueryResources(Budget, long.MaxValue);
        using (var store = Store(account, keyed))
        {
            if (fail)
            {
                var error = await Assert.That(async () => await store.BuildAsync(Rows(), CancellationToken.None)).Throws<InvalidOperationException>();
                await Assert.That(error!.Message).IsEqualTo("build failed");
            }
            else
            {
                await store.BuildAsync(Rows(), CancellationToken.None);
                var pairs = await store.ProbeAsync(CancellationToken.None).ToArrayAsync();
                await Assert.That(pairs.Length).IsEqualTo(1);
                await Assert.That(pairs[0].Left).IsNull();
                await Assert.That(pairs[0].Right!["k"]).IsEqualTo(1L);
            }

            await Assert.That(closed).IsTrue();
        }

        await SqlSpillFixture.ReleasedAsync(account);

        async IAsyncEnumerable<Row> Rows()
        {
            try
            {
                yield return Cell(1L);
                await Task.Yield();
                if (fail)
                {
                    throw new InvalidOperationException("build failed");
                }
            }
            finally
            {
                await Task.Yield();
                closed = true;
            }
        }
    }

    /// <summary>Closing during preserved-row replay returns files and reservations, including cancellation.</summary>
    /// <param name="keyed">Whether to join by equality.</param>
    /// <param name="cancel">Whether the reader is cancelled after the first preserved row.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(true, false)]
    [Arguments(true, true)]
    [Arguments(false, false)]
    [Arguments(false, true)]
    public async Task UnmatchedReplayClosesEarly(bool keyed, bool cancel)
    {
        using var account = new SqlQueryResources(Budget, long.MaxValue);
        using var source = new CancellationTokenSource();
        using (var store = Store(account, keyed))
        {
            const int count = 300;
            var rows = new Row[count];
            for (var index = 0; index < count; index++)
            {
                rows[index] = Cell(index);
            }

            await store.BuildAsync(rows.ToAsyncEnumerable(), CancellationToken.None);
            using var consumer = new CancellationTokenSource();
            await using var reader = store.ProbeAsync(source.Token).GetAsyncEnumerator(consumer.Token);
            await Assert.That(await reader.MoveNextAsync()).IsTrue();
            await Assert.That(reader.Current.Left).IsNull();
            await Assert.That(reader.Current.Right!["k"]).IsEqualTo(0);
            if (cancel)
            {
                await source.CancelAsync();
                await Assert.That(async () => await reader.MoveNextAsync()).Throws<OperationCanceledException>();
            }
        }

        await SqlSpillFixture.ReleasedAsync(account);
    }

    /// <summary>Candidate preparation can complete or fail after yielding without leaking replay state.</summary>
    /// <param name="fail">Whether candidate preparation fails.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task PredicatePreparationReleasesReplay(bool fail)
    {
        using var account = new SqlQueryResources(Budget, long.MaxValue);
        var prepared = 0;
        var probe = new object[] { Cell(1L) }.ToAsyncEnumerable();
        using (var store = new SqlPackedPredicateJoin(account, probe, ["k"], new(static _ => true, null, Prepare), "FULL"))
        {
            await store.BuildAsync(new Row[] { Cell(1L) }.ToAsyncEnumerable(), CancellationToken.None);
            if (fail)
            {
                var error = await Assert.That(async () => await store.ProbeAsync(CancellationToken.None).ToArrayAsync()).Throws<InvalidOperationException>();
                await Assert.That(error!.Message).IsEqualTo("prepare failed");
            }
            else
            {
                var pairs = await store.ProbeAsync(CancellationToken.None).ToArrayAsync();
                await Assert.That(pairs.Length).IsEqualTo(1);
                await Assert.That(((Row)pairs[0].Left!)["k"]).IsEqualTo(1L);
                await Assert.That(pairs[0].Right!["k"]).IsEqualTo(1L);
            }

            await Assert.That(prepared).IsEqualTo(1);
        }

        await SqlSpillFixture.ReleasedAsync(account);

        async ValueTask Prepare(SqlJoinPair pair, CancellationToken token)
        {
            await Task.Yield();
            token.ThrowIfCancellationRequested();
            await Assert.That(pair.Right!["k"]).IsEqualTo(1L);
            prepared++;
            if (fail)
            {
                throw new InvalidOperationException("prepare failed");
            }
        }
    }

    /// <summary>Creates a preserved-build join with an empty probe.</summary>
    /// <param name="account">Resource owner.</param>
    /// <param name="keyed">Whether to join by equality.</param>
    /// <returns>Owned join.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ISqlJoinStore Store(SqlQueryResources account, bool keyed) => keyed
        ? new SqlPackedKeyJoin(account, AsyncEnumerable.Empty<object>(), ["k"], ("k", "k", [], new([], false)), "RIGHT")
        : new SqlPackedPredicateJoin(account, AsyncEnumerable.Empty<object>(), ["k"], new(static _ => true, null, null), "RIGHT");

    /// <summary>Creates a stored build row.</summary>
    /// <param name="key">Key value.</param>
    /// <returns>Build row.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Dictionary<string, object?> Cell(object key) => new() { ["k"] = key };
}
