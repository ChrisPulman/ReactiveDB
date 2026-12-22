// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks isolation of recursive row budgets between query executions.</summary>
public sealed class RecursiveLimitIsolationTests
{
    /// <summary>Finite sequence that fits the smaller budget.</summary>
    private const string ThreeRows = "WITH RECURSIVE t(n) AS (SELECT 1 UNION ALL SELECT n + 1 FROM t WHERE n < 3) SELECT n FROM t";

    /// <summary>Finite sequence that exceeds the smaller budget.</summary>
    private const string FourRows = "WITH RECURSIVE t(n) AS (SELECT 1 UNION ALL SELECT n + 1 FROM t WHERE n < 4) SELECT n FROM t";

    /// <summary>Size of the smaller row budget.</summary>
    private const int SmallBudget = 3;

    /// <summary>Size of the larger row budget.</summary>
    private const int LargeBudget = 4;

    /// <summary>Each replay and overlapping enumeration receives its own full row budget.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task RepeatedAndOverlappingEnumerationsHaveIndependentBudgets()
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("SET recursive_max_rows = 3", CancellationToken.None);
        var query = database.Current.QuerySql(ThreeRows, CancellationToken.None);

        await Assert.That(await query.CountAsync()).IsEqualTo(SmallBudget);
        await Assert.That(await query.CountAsync()).IsEqualTo(SmallBudget);

        await using var first = query.GetAsyncEnumerator();
        await using var second = query.GetAsyncEnumerator();
        for (var expected = 1; expected <= SmallBudget; expected++)
        {
            await Assert.That(await first.MoveNextAsync()).IsTrue();
            await Assert.That(first.Current["n"]).IsEqualTo(expected);
            await Assert.That(await second.MoveNextAsync()).IsTrue();
            await Assert.That(second.Current["n"]).IsEqualTo(expected);
        }

        await Assert.That(await first.MoveNextAsync()).IsFalse();
        await Assert.That(await second.MoveNextAsync()).IsFalse();
        await Assert.That(await query.CountAsync()).IsEqualTo(SmallBudget);
    }

    /// <summary>Exhausting one handle's budget leaves an overlapping handle and later executions independent.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task ExceedingOneHandleBudgetDoesNotAffectAnother()
    {
        var limited = new Database();
        var allowed = new Database();
        _ = await limited.ExecuteSqlAsync("SET recursive_max_rows = 3", CancellationToken.None);
        _ = await allowed.ExecuteSqlAsync("SET recursive_max_rows = 4", CancellationToken.None);
        var limitedQuery = limited.Current.QuerySql(FourRows, CancellationToken.None);
        var allowedQuery = allowed.Current.QuerySql(FourRows, CancellationToken.None);
        await using var first = limitedQuery.GetAsyncEnumerator();
        await using var second = allowedQuery.GetAsyncEnumerator();

        for (var expected = 1; expected <= SmallBudget; expected++)
        {
            await Assert.That(await first.MoveNextAsync()).IsTrue();
            await Assert.That(first.Current["n"]).IsEqualTo(expected);
            await Assert.That(await second.MoveNextAsync()).IsTrue();
            await Assert.That(second.Current["n"]).IsEqualTo(expected);
        }

        await Assert.That(async () => await first.MoveNextAsync()).Throws<InvalidOperationException>();
        await Assert.That(await second.MoveNextAsync()).IsTrue();
        await Assert.That(second.Current["n"]).IsEqualTo(LargeBudget);
        await Assert.That(await second.MoveNextAsync()).IsFalse();
        await Assert.That(async () => await limitedQuery.ToArrayAsync()).Throws<InvalidOperationException>();
        await Assert.That(await allowedQuery.CountAsync()).IsEqualTo(LargeBudget);
    }
}
