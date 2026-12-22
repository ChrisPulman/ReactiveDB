// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks lateral correlation multiplicity, volatile evaluation and failure disposal.</summary>
public sealed class QueryLateralTests
{
    /// <summary>Correlation bound.</summary>
    private const int Bound = 2;

    /// <summary>Repeated outer row count.</summary>
    private const int OuterCount = 3;

    /// <summary>Expected joined row count.</summary>
    private const int JoinedCount = 6;

    /// <summary>Projected sequence value.</summary>
    private const string ValueColumn = "value";

    /// <summary>Single outer input for failure disposal.</summary>
    private static readonly int[] FailureInput = [1];

    /// <summary>Repeated correlation keys preserve every occurrence and every dependent row.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RepeatedCorrelationPreservesMultiplicity()
    {
        const string sql = "SELECT a.id, b.i FROM (VALUES (2),(2),(2)) a(id) "
            + "CROSS JOIN LATERAL range(a.id) b(i) ORDER BY b.i";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(JoinedCount);
        for (var index = 0; index < rows.Length; index++)
        {
            await Assert.That(rows[index]["id"]).IsEqualTo(Bound);
            await Assert.That(rows[index]["i"]).IsEqualTo((long)(index / OuterCount));
        }
    }

    /// <summary>Equal correlation keys cannot reuse a volatile dependent result.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task VolatileInputIsEvaluatedPerOuterOccurrence()
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE SEQUENCE lateral_ids", CancellationToken.None);
        const string sql = "SELECT b.value FROM (VALUES (1),(1),(1)) a(id) "
            + "CROSS JOIN LATERAL (SELECT nextval('lateral_ids') + a.id - 1 AS value) b";
        var rows = await database.ExecuteReturningAsync(sql, CancellationToken.None);
        await Assert.That(rows.Count).IsEqualTo(OuterCount);
        for (var index = 0; index < rows.Count; index++)
        {
            await Assert.That(rows[index][ValueColumn]).IsEqualTo((long)index + 1);
        }

        var current = await database.Current.QuerySql("SELECT currval('lateral_ids') AS value", CancellationToken.None).SingleAsync();
        await Assert.That(current[ValueColumn]).IsEqualTo((long)OuterCount);
    }

    /// <summary>Disposes an active inner iterator when a lateral predicate fails.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task InnerEnumeratorIsDisposedOnPredicateFailure()
    {
        var disposed = false;
        Func<int, int, bool> condition = static (_, _) => throw new InvalidOperationException("predicate failure");
        var query = FailureInput.ToAsyncEnumerable().LateralJoin(
            (_, _) => Inner(),
            condition,
            (static (left, right) => left + right, null),
            CancellationToken.None);
        await Assert.That(async () => await query.ToArrayAsync()).Throws<InvalidOperationException>();
        await Assert.That(disposed).IsTrue();

        async IAsyncEnumerable<int> Inner()
        {
            try
            {
                await Task.CompletedTask;
                yield return 1;
            }
            finally
            {
                disposed = true;
            }
        }
    }
}
