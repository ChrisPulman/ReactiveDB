// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using TUnit.Assertions.Enums;

namespace ReactiveDB.Tests;

/// <summary>Compares batch and scalar SQL series filters.</summary>
public sealed class SqlSeriesBetweenTests
{
    /// <summary>Compares complete ordered results, including vector tails and scalar fallback.</summary>
    /// <param name="source">Input series.</param>
    /// <param name="predicate">Filter under test.</param>
    /// <param name="count">Expected number of matches.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("range(515)", "i BETWEEN 259 AND 514", 256)]
    [Arguments("generate_series(1028, 0, -2)", "I between +1 and 521", 260)]
    [Arguments("range(515)", "i BETWEEN 516 AND 900", 0)]
    [Arguments("range(515)", "i BETWEEN 10 AND 9", 0)]
    [Arguments("range(NULL)", "i BETWEEN 1 AND 10", 0)]
    [Arguments("range(4)", "i BETWEEN NULL AND 2", 0)]
    [Arguments("range(4)", "NULL BETWEEN 0 AND 2", 0)]
    [Arguments("range(4)", "i BETWEEN -9223372036854775809 AND 2", 3)]
    [Arguments("range(4)", "i BETWEEN 2 AND 9223372036854775808", 2)]
    [Arguments("generate_series(9223372036854775806, 9223372036854775807)", "i BETWEEN 9223372036854775806 AND 9223372036854775807", 2)]
    [Arguments("generate_series(-9223372036854775807, -9223372036854775808, -1)", "i BETWEEN -9223372036854775808 AND -9223372036854775808", 1)]
    public async Task MatchesScalarFilter(string source, string predicate, int count)
    {
        var snapshot = new Database().Current;
        var query = $"SELECT i FROM {source} t(i) WHERE ";
        var actual = await snapshot.QuerySql(query + predicate, CancellationToken.None).Select(static row => (long)row["i"]!).ToArrayAsync();
        var expected = await snapshot.QuerySql($"{query}({predicate})", CancellationToken.None).Select(static row => (long)row["i"]!).ToArrayAsync();
        await Assert.That(actual.Length).IsEqualTo(count);
        await Assert.That(actual).IsEquivalentTo(expected, CollectionOrdering.Matching);
    }

    /// <summary>Stops a filtered scan as soon as the SQL limit is met.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task LimitDisposesActiveBatch()
    {
        const string query = "SELECT i FROM range(9223372036854775807) t(i) WHERE i BETWEEN 100 AND 9223372036854775807 LIMIT 1";
        const long firstMatch = 100L;

        var row = await new Database().Current.QuerySql(query, CancellationToken.None).SingleAsync();
        await Assert.That(row["i"]).IsEqualTo(firstMatch);
    }

    /// <summary>Cancels a running scan that would otherwise traverse an unbounded number of rejected batches.</summary>
    /// <param name="cancelStatement">Use the statement token instead of the consumer token.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task CancellationWhileScanningRejectedBatches(bool cancelStatement)
    {
        const string query = "SELECT i FROM range(9223372036854775807) t(i) WHERE i BETWEEN 0 AND 0";
        const int cancelDelayMilliseconds = 20;
        const int timeoutSeconds = 5;

        using var cancellation = new CancellationTokenSource();
        var snapshot = new Database().Current;
        var rows = snapshot.QuerySql(query, cancelStatement ? cancellation.Token : CancellationToken.None);
        await using var cursor = rows.GetAsyncEnumerator(cancelStatement ? CancellationToken.None : cancellation.Token);
        await Assert.That(await cursor.MoveNextAsync()).IsTrue();
        await Assert.That(cursor.Current["i"]).IsEqualTo(0L);
        await Assert.That(async () => await Task.Run(async () =>
        {
            cancellation.CancelAfter(TimeSpan.FromMilliseconds(cancelDelayMilliseconds));
            return await cursor.MoveNextAsync();
        }).WaitAsync(TimeSpan.FromSeconds(timeoutSeconds))).Throws<OperationCanceledException>();
    }
}
