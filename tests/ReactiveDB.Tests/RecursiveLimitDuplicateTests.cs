// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks row budgeting before recursive UNION duplicate elimination.</summary>
public sealed class RecursiveLimitDuplicateTests
{
    /// <summary>Counts duplicate anchor and recursive candidates, even when UNION removes them.</summary>
    /// <param name="definition">Recursive CTE definition.</param>
    /// <param name="limit">Maximum raw rows.</param>
    /// <param name="exceedsLimit">Whether the candidate count exceeds the limit.</param>
    /// <param name="cancellationToken">Timeout cancellation.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Timeout(TestHangGuard.Milliseconds)]
    [Arguments("VALUES (1), (1) UNION SELECT n FROM t WHERE n < 0", 1, true)]
    [Arguments("VALUES (1), (1) UNION SELECT n FROM t WHERE n < 0", 2, false)]
    [Arguments("SELECT 1 UNION SELECT r.n FROM t r JOIN (VALUES (1), (2)) e(x) ON r.n = 1", 2, true)]
    [Arguments("SELECT 1 UNION SELECT r.n FROM t r JOIN (VALUES (1), (2)) e(x) ON r.n = 1", 3, false)]
    public async Task CountsDuplicatesBeforeElimination(string definition, int limit, bool exceedsLimit, CancellationToken cancellationToken)
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync($"SET recursive_max_rows = {limit}", cancellationToken);
        var sql = $"WITH RECURSIVE t(n) AS ({definition}) SELECT n FROM t";
        if (exceedsLimit)
        {
            var exception = await Assert.That(async () => await database.Current.QuerySql(sql, cancellationToken).ToArrayAsync(cancellationToken))
                .Throws<InvalidOperationException>();
            await Assert.That(exception!.Message).Contains("recursive_max_rows");
        }
        else
        {
            var rows = await database.Current.QuerySql(sql, cancellationToken).ToArrayAsync(cancellationToken);
            await Assert.That(rows.Length).IsEqualTo(1);
            await Assert.That(rows[0]["n"]).IsEqualTo(1);
        }
    }

    /// <summary>An empty anchor consumes no row budget and produces no recursive candidates.</summary>
    /// <param name="cancellationToken">Timeout cancellation.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Timeout(TestHangGuard.Milliseconds)]
    public async Task EmptyAnchorDoesNotConsumeRows(CancellationToken cancellationToken)
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("SET recursive_max_rows = 1", cancellationToken);
        const string sql = "WITH RECURSIVE t(n) AS (SELECT i FROM range(0) r(i) UNION SELECT n FROM t) SELECT n FROM t";
        var rows = await database.Current.QuerySql(sql, cancellationToken).ToArrayAsync(cancellationToken);
        await Assert.That(rows.Length).IsEqualTo(0);
    }
}
