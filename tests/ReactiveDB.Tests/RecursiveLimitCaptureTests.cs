// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks capture and replay of recursive row limits.</summary>
public sealed class RecursiveLimitCaptureTests
{
    /// <summary>Expected count.</summary>
    private const int ExpectedCount = 4;

    /// <summary>A sequence exceeding the restricted session limit.</summary>
    private const string Sequence = "WITH RECURSIVE t(n) AS (SELECT 1 UNION ALL SELECT n + 1 FROM t WHERE n < 4) SELECT n FROM t";

    /// <summary>Binding captures the limit before deferred enumeration and retains it on replay.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task QueryRetainsBoundLimitAfterReset()
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("SET recursive_max_rows = 3", default);
        var query = database.Current.QuerySql(Sequence, default);
        _ = await database.ExecuteSqlAsync("RESET recursive_max_rows", default);

        await Assert.That(async () => await query.ToArrayAsync()).Throws<InvalidOperationException>();
        await Assert.That(async () => await query.ToArrayAsync()).Throws<InvalidOperationException>();
        var rows = await database.Current.QuerySql(Sequence, default).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(ExpectedCount);
    }

    /// <summary>Prepared executions capture their execution limit and replay independently after reset.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task PreparedExecutionRetainsBoundLimitAfterReset()
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync($"PREPARE limited_recursive AS {Sequence}", default);
        _ = await database.ExecuteSqlAsync("SET recursive_max_rows = 3", default);
        var query = database.Current.QuerySql("EXECUTE limited_recursive", default);
        _ = await database.ExecuteSqlAsync("RESET recursive_max_rows", default);

        await Assert.That(async () => await query.ToArrayAsync()).Throws<InvalidOperationException>();
        await Assert.That(async () => await query.ToArrayAsync()).Throws<InvalidOperationException>();
        var rows = await database.Current.QuerySql("EXECUTE limited_recursive", default).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(ExpectedCount);
        await Assert.That(rows[0]["n"]).IsEqualTo(1);
        await Assert.That(rows[3]["n"]).IsEqualTo(ExpectedCount);
    }
}
