// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks mutually recursive common table expressions.</summary>
public sealed class MutualRecursionTests
{
    /// <summary>Expected value two.</summary>
    private const int Two = 2;

    /// <summary>Expected value three.</summary>
    private const int Three = 3;

    /// <summary>Expected value four.</summary>
    private const int Four = 4;

    /// <summary>Uses previous-generation rows even when one member initially has no rows.</summary>
    /// <param name="token">Timeout cancellation.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Timeout(TestHangGuard.Milliseconds)]
    public async Task EmptyWorkingSetAndReplay(CancellationToken token)
    {
        const string sql = "WITH RECURSIVE a(n) AS (SELECT 0 UNION ALL SELECT n + 1 FROM b WHERE n < 4), "
            + "b(n) AS (SELECT i FROM range(0) t(i) UNION ALL SELECT n + 1 FROM a WHERE n < 4) "
            + "SELECT n FROM a ORDER BY n";

        // The empty range still contributes its BIGINT declaration to both members.
        await GroupingAssertions.CheckAsync(sql, [[0L], [(long)Two], [(long)Four]], token);
    }

    /// <summary>Maintains separate visited sets for each recursive relation.</summary>
    /// <param name="token">Timeout cancellation.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Timeout(TestHangGuard.Milliseconds)]
    public async Task UnionDeduplicatesPerRelation(CancellationToken token)
    {
        const string sql = "WITH RECURSIVE a(n) AS (VALUES (1),(1) UNION SELECT n FROM b), "
            + "b(n) AS (VALUES (1),(1) UNION SELECT n FROM a) "
            + "SELECT a.n AS left_value, b.n AS right_value FROM a JOIN b ON a.n = b.n";
        await GroupingAssertions.CheckAsync(sql, [[1, 1]], token);
    }

    /// <summary>Advances a cycle of three independent recursive members.</summary>
    /// <param name="token">Timeout cancellation.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Timeout(TestHangGuard.Milliseconds)]
    public async Task ThreeMembers(CancellationToken token)
    {
        const string sql = "WITH RECURSIVE a(n) AS (SELECT 0 UNION ALL SELECT n + 1 FROM b WHERE n < 3), "
            + "b(n) AS (SELECT 0 UNION ALL SELECT n + 1 FROM c WHERE n < 3), "
            + "c(n) AS (SELECT 0 UNION ALL SELECT n + 1 FROM a WHERE n < 3) "
            + "SELECT a.n AS av, b.n AS bv, c.n AS cv FROM a JOIN b ON a.n = b.n JOIN c ON b.n = c.n ORDER BY av";
        await GroupingAssertions.CheckAsync(sql, [[0, 0, 0], [1, 1, 1], [Two, Two, Two], [Three, Three, Three]], token);
    }

    /// <summary>Binds materialization options and forward-referenced helper definitions.</summary>
    /// <param name="token">Timeout cancellation.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Timeout(TestHangGuard.Milliseconds)]
    public async Task HelperDependenciesAndMaterialization(CancellationToken token)
    {
        const string sql = "WITH RECURSIVE a(n) AS MATERIALIZED (SELECT start_value FROM helper UNION ALL SELECT n + 1 FROM b WHERE n < 3), "
            + "b(n) AS NOT MATERIALIZED (SELECT start_value FROM helper UNION ALL SELECT n + 1 FROM a WHERE n < 3), "
            + "helper(start_value) AS (SELECT v FROM later), later(v) AS (VALUES (0)) SELECT n FROM a ORDER BY n";
        await GroupingAssertions.CheckAsync(sql, [[0], [1], [Two], [Three]], token);
    }

    /// <summary>Stops an otherwise unbounded mutual recursion after a finite limit.</summary>
    /// <param name="cancellationToken">Timeout cancellation.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Timeout(TestHangGuard.Milliseconds)]
    public async Task LimitStopsUnboundedCycle(CancellationToken cancellationToken)
    {
        const string sql = "WITH RECURSIVE a(n) AS (SELECT 0 UNION ALL SELECT n + 1 FROM b), "
            + "b(n) AS (SELECT 0 UNION ALL SELECT n + 1 FROM a) SELECT n FROM a LIMIT 4";
        var rows = await new Database().Current.QuerySql(sql, cancellationToken).ToArrayAsync(cancellationToken);
        await Assert.That(rows.Length).IsEqualTo(Four);
        for (var i = 0; i < rows.Length; i++)
        {
            await Assert.That(rows[i]["n"]).IsEqualTo(i);
        }
    }

    /// <summary>Cancelling one reader does not affect an interleaved reader or subsequent replay.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task IndependentReaders()
    {
        const string sql = "WITH RECURSIVE a(n) AS (SELECT 0 UNION ALL SELECT n + 1 FROM b WHERE n < 3), "
            + "b(n) AS (SELECT 0 UNION ALL SELECT n + 1 FROM a WHERE n < 3) SELECT n FROM b";
        using var source = new CancellationTokenSource();
        var query = new Database().Current.QuerySql(sql, CancellationToken.None);
        await using var first = query.GetAsyncEnumerator(source.Token);
        await using var second = query.GetAsyncEnumerator();
        await Assert.That(await first.MoveNextAsync()).IsTrue();
        await Assert.That(await second.MoveNextAsync()).IsTrue();
        await source.CancelAsync();
        await Assert.That(async () => await first.MoveNextAsync()).Throws<OperationCanceledException>();
        for (var expected = 1; expected < Four; expected++)
        {
            await Assert.That(await second.MoveNextAsync()).IsTrue();
            await Assert.That(second.Current["n"]).IsEqualTo(expected);
        }

        await Assert.That(await second.MoveNextAsync()).IsFalse();
        await Assert.That(await query.CountAsync()).IsEqualTo(Four);
        using var statement = new CancellationTokenSource();
        using var reader = new CancellationTokenSource();
        var linked = new Database().Current.QuerySql(sql, statement.Token);
        await Assert.That(await linked.CountAsync(reader.Token)).IsEqualTo(Four);
    }

    /// <summary>Writes a mutually generated sequence without changing the prior snapshot.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task InsertFromCycle()
    {
        var database = new Database();
        var token = CancellationToken.None;
        _ = await database.ExecuteSqlAsync("CREATE TABLE generated_rows (id INT PRIMARY KEY)", token);
        var prior = database.Current;
        const string sql = "WITH RECURSIVE a(n) AS (SELECT 0 UNION ALL SELECT n + 1 FROM b WHERE n < 3), "
            + "b(n) AS (SELECT 0 UNION ALL SELECT n + 1 FROM a WHERE n < 3) INSERT INTO generated_rows SELECT n FROM a";
        await Assert.That(await database.ExecuteSqlAsync(sql, token)).IsEqualTo((long)Four);
        const string read = "SELECT id FROM generated_rows ORDER BY id";
        await Assert.That(await prior.QuerySql(read, token).CountAsync()).IsEqualTo(0);
        var rows = await database.Current.QuerySql(read, token).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(Four);
        for (var i = 0; i < rows.Length; i++)
        {
            await Assert.That(rows[i]["id"]).IsEqualTo(i);
        }
    }

    /// <summary>Rejects unsupported or invalid cyclic definitions.</summary>
    /// <param name="sql">Invalid query.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("WITH RECURSIVE a(n) AS (SELECT 0, 1 UNION ALL SELECT n FROM b), b(n) AS (SELECT 0 UNION ALL SELECT n FROM a) SELECT n FROM a")]
    [Arguments("WITH RECURSIVE a(n) AS (SELECT 0 UNION ALL SELECT n, n AS extra FROM b), b(n) AS (SELECT 0 UNION ALL SELECT n FROM a) SELECT n FROM a")]
    [Arguments("WITH RECURSIVE a(n) AS (SELECT n FROM b), b(n) AS (SELECT 0 UNION ALL SELECT n FROM a) SELECT n FROM a")]
    [Arguments("WITH RECURSIVE a(n) AS (SELECT n FROM b UNION ALL SELECT 1), b(n) AS (SELECT 0 UNION ALL SELECT n FROM a) SELECT n FROM a")]
    public async Task InvalidCycles(string sql) =>
        await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
}
