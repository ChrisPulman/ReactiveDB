// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises independent enumerations of recursive common table expressions.</summary>
public sealed class RecursiveReplayTests
{
    /// <summary>The finite recursive sequence shared by these tests.</summary>
    private const string Sequence = "WITH RECURSIVE t(n) AS (SELECT 1 UNION ALL SELECT n + 1 FROM t WHERE n < 50) ";

    /// <summary>All generated rows.</summary>
    private const string ReadAll = $"{Sequence}SELECT n FROM t";

    /// <summary>Full sequence length.</summary>
    private const int Length = 50;

    /// <summary>Outer page size.</summary>
    private const int Limit = 5;

    /// <summary>Finishes a recursive scan with separate query and enumeration tokens.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task LinkedCancellation()
    {
        using var source = new CancellationTokenSource();
        using var reader = new CancellationTokenSource();
        var query = new Database().Current.QuerySql(ReadAll, source.Token);
        await AssertSequence(await query.ToArrayAsync(reader.Token), Length);
    }

    /// <summary>Replays the complete recursive result on successive enumerations of one query.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task RepeatedEnumeration()
    {
        var query = new Database().Current.QuerySql(ReadAll, CancellationToken.None);
        await AssertSequence(await query.ToArrayAsync(), Length);
        await AssertSequence(await query.ToArrayAsync(), Length);
    }

    /// <summary>Interleaved cursors over one query each receive the complete sequence.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task ConcurrentEnumeration()
    {
        var query = new Database().Current.QuerySql(ReadAll, CancellationToken.None);
        await using var first = query.GetAsyncEnumerator();
        await using var second = query.GetAsyncEnumerator();
        for (var expected = 1; expected <= Length; expected++)
        {
            await Assert.That(await first.MoveNextAsync()).IsTrue();
            await Assert.That(await second.MoveNextAsync()).IsTrue();
            await Assert.That(first.Current["n"]).IsEqualTo(expected);
            await Assert.That(second.Current["n"]).IsEqualTo(expected);
        }

        await Assert.That(await first.MoveNextAsync()).IsFalse();
        await Assert.That(await second.MoveNextAsync()).IsFalse();
    }

    /// <summary>Cancelling one recursive cursor leaves another cursor and a later replay usable.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task CancellationIsIsolated()
    {
        using var cancellation = new CancellationTokenSource();
        var query = new Database().Current.QuerySql(ReadAll, CancellationToken.None);
        await using var cancelled = query.GetAsyncEnumerator(cancellation.Token);
        await using var survivor = query.GetAsyncEnumerator();
        await Assert.That(await cancelled.MoveNextAsync()).IsTrue();
        await Assert.That(await survivor.MoveNextAsync()).IsTrue();
        await cancellation.CancelAsync();
        await Assert.That(async () => await cancelled.MoveNextAsync()).Throws<OperationCanceledException>();
        for (var expected = 2; expected <= Length; expected++)
        {
            await Assert.That(await survivor.MoveNextAsync()).IsTrue();
            await Assert.That(survivor.Current["n"]).IsEqualTo(expected);
        }

        await Assert.That(await survivor.MoveNextAsync()).IsFalse();
        await AssertSequence(await query.ToArrayAsync(), Length);
    }

    /// <summary>Applies the outer limit on each enumeration without changing later results.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task OuterLimitReplays()
    {
        var snapshot = new Database().Current;
        var limited = snapshot.QuerySql($"{ReadAll} LIMIT 5", CancellationToken.None);
        await AssertSequence(await limited.ToArrayAsync(), Limit);
        await AssertSequence(await limited.ToArrayAsync(), Limit);
        await AssertSequence(await snapshot.QuerySql(ReadAll, CancellationToken.None).ToArrayAsync(), Length);
    }

    /// <summary>Both references to a recursive CTE in a self join see all rows on replay.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task SelfJoinReplays()
    {
        var query = new Database().Current.QuerySql($"{Sequence}SELECT n FROM t AS a JOIN t AS b USING (n) ORDER BY n", CancellationToken.None);
        await AssertSequence(await query.ToArrayAsync(), Length);
        await AssertSequence(await query.ToArrayAsync(), Length);
    }

    /// <summary>Asserts the exact ordered sequence from one through the requested count.</summary>
    /// <param name="rows">The query result rows.</param>
    /// <param name="count">The expected number of rows.</param>
    /// <returns>The assertion task.</returns>
    private static async Task AssertSequence(IReadOnlyDictionary<string, object?>[] rows, int count)
    {
        await Assert.That(rows.Length).IsEqualTo(count);
        for (var index = 0; index < count; index++)
        {
            await Assert.That(rows[index]["n"]).IsEqualTo(index + 1);
        }
    }
}
