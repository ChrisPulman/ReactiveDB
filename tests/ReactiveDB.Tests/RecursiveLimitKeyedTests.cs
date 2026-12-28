// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks recursion limits for keyed accumulated state.</summary>
public sealed class RecursiveLimitKeyedTests
{
    /// <summary>The value after two recursive generations.</summary>
    private const int FinalValue = 2;

    /// <summary>A single key is replaced by two successive recursive candidates.</summary>
    private const string Query = "WITH RECURSIVE t(id, v) USING KEY (id) AS "
        + "(SELECT 1, 0 UNION ALL SELECT id, v + 1 FROM t WHERE v < 2) TABLE t";

    /// <summary>Allows two recursive generations after the anchor at iteration zero.</summary>
    /// <param name="token">Timeout cancellation.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Timeout(TestHangGuard.Milliseconds)]
    public async Task IterationsAtLimit(CancellationToken token)
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("SET recursive_max_iterations = 2", token);
        var rows = await database.Current.QuerySql(Query, token).ToArrayAsync(token);
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0]["v"]).IsEqualTo(FinalValue);
    }

    /// <summary>Rejects a recursive generation beyond the configured limit.</summary>
    /// <param name="token">Timeout cancellation.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Timeout(TestHangGuard.Milliseconds)]
    public async Task IterationsOverLimit(CancellationToken token)
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("SET recursive_max_iterations = 1", token);
        var error = await Assert.That(async () => await database.Current.QuerySql(Query, token).ToArrayAsync(token))
            .Throws<InvalidOperationException>();
        await Assert.That(error?.Message).Contains("recursive_max_iterations");
    }

    /// <summary>Allows the anchor and both replacements when all three fit the row budget.</summary>
    /// <param name="token">Timeout cancellation.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Timeout(TestHangGuard.Milliseconds)]
    public async Task CandidatesAtRowLimit(CancellationToken token)
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("SET recursive_max_rows = 3", token);
        var rows = await database.Current.QuerySql(Query, token).ToArrayAsync(token);
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0]["v"]).IsEqualTo(FinalValue);
    }

    /// <summary>Charges replacements as candidates even though the final keyed table has one row.</summary>
    /// <param name="token">Timeout cancellation.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Timeout(TestHangGuard.Milliseconds)]
    public async Task CandidatesOverRowLimit(CancellationToken token)
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("SET recursive_max_rows = 2", token);
        var error = await Assert.That(async () => await database.Current.QuerySql(Query, token).ToArrayAsync(token))
            .Throws<InvalidOperationException>();
        await Assert.That(error?.Message).Contains("recursive_max_rows");
    }
}
