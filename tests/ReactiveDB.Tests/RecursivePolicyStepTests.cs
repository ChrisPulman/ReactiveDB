// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks recursive output policies contributed by the recursive step.</summary>
public sealed class RecursivePolicyStepTests
{
    /// <summary>Applies the step's collation to an unannotated seed in the outer query.</summary>
    /// <param name="operation">Recursive set operator.</param>
    /// <param name="cancellationToken">Timeout cancellation.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Timeout(TestHangGuard.Milliseconds)]
    [Arguments("UNION")]
    [Arguments("UNION ALL")]
    public async Task StepCollationPromotesSeedOutput(string operation, CancellationToken cancellationToken)
    {
        var sql = $"WITH RECURSIVE t(v, n) AS (SELECT 'A', 0 {operation} SELECT 'a' COLLATE nocase, n + 1 FROM t WHERE n < 1) SELECT v = 'a' AS matched, n FROM t ORDER BY n";
        var rows = await new Database().Current.QuerySql(sql, cancellationToken).ToArrayAsync(cancellationToken);
        const int expectedRows = 2;
        await Assert.That(rows.Length).IsEqualTo(expectedRows);
        await Assert.That((bool)rows[0]["matched"]!).IsTrue();
        await Assert.That((bool)rows[1]["matched"]!).IsTrue();
    }

    /// <summary>Propagates the step policy through a reference to another output position.</summary>
    /// <param name="operation">Recursive set operator.</param>
    /// <param name="cancellationToken">Timeout cancellation.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Timeout(TestHangGuard.Milliseconds)]
    [Arguments("UNION")]
    [Arguments("UNION ALL")]
    public async Task StepCollationPropagatesAcrossOutputPositions(string operation, CancellationToken cancellationToken)
    {
        var sql = $"WITH RECURSIVE t(x, y, n) AS (SELECT 'A', 'B', 0 {operation} SELECT y, 'a' COLLATE nocase, n + 1 FROM t WHERE n < 1) "
            + "SELECT x = 'a' AS xmatch, y = 'b' AS ymatch, n FROM t ORDER BY n";
        var rows = await new Database().Current.QuerySql(sql, cancellationToken).ToArrayAsync(cancellationToken);
        const int expectedRows = 2;
        await Assert.That(rows.Length).IsEqualTo(expectedRows);
        await Assert.That((bool)rows[0]["xmatch"]!).IsTrue();
        await Assert.That((bool)rows[0]["ymatch"]!).IsTrue();
        await Assert.That((bool)rows[1]["xmatch"]!).IsFalse();
        await Assert.That((bool)rows[1]["ymatch"]!).IsFalse();
    }
}
