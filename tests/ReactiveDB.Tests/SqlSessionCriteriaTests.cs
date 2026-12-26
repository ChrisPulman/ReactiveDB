// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveUI.Primitives;

namespace ReactiveDB.Tests;

/// <summary>Checks acceptance criteria that depend on a session, concurrent executions or committed observations.</summary>
public sealed class SqlSessionCriteriaTests
{
    /// <summary>Ranks grouped totals through a derived table.</summary>
    private const string Leaders = "SELECT region, category, total, position FROM (SELECT region, category, total, "
        + "row_number() OVER (PARTITION BY region ORDER BY total DESC, category) AS position "
        + "FROM (SELECT region, category, sum(v) AS total FROM sales GROUP BY ALL) g) r WHERE position = 1 ORDER BY region";

    /// <summary>SQLFRONT-11 binds a repeated argument and forgets a deallocated statement.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task PreparedStatementLifecycle()
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("PREPARE p(INTEGER) AS SELECT $1 + $1 AS x", CancellationToken.None);
        await Assert.That(await SqlCriterionRows.ReadAsync(database.Current, "EXECUTE p(21)")).IsEqualTo("42");
        _ = await database.ExecuteSqlAsync("DEALLOCATE PREPARE p", CancellationToken.None);
        var thrown = await Assert.That(async () => await SqlCriterionRows.ReadAsync(database.Current, "EXECUTE p(1)")).Throws<InvalidOperationException>();
        await Assert.That(thrown!.Message).Contains("Unknown prepared statement");
    }

    /// <summary>SQLFRONT-12 returns SQL text supplied as a value without executing it.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task BoundTextIsNotExecuted()
    {
        const string text = "x'; SELECT 999; --";
        var rows = await SqlParameters.Prepare("SELECT $1 AS x").Bind(text).Query(new Database().Current, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0]["x"]).IsEqualTo(text);
    }

    /// <summary>SQLFRONT-13 reads a variable, then null after reset.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task VariableReadsAfterReset()
    {
        const string read = "SELECT getvariable('n') AS x";
        var database = new Database();
        _ = await database.ExecuteSqlAsync("SET VARIABLE n = 7", CancellationToken.None);
        await Assert.That(await SqlCriterionRows.ReadAsync(database.Current, read)).IsEqualTo("7");
        _ = await database.ExecuteSqlAsync("RESET VARIABLE n", CancellationToken.None);
        await Assert.That(await SqlCriterionRows.ReadAsync(database.Current, read)).IsEqualTo("NULL");
    }

    /// <summary>SQLFRONT-16 rejects excessive nesting and leaves the session usable.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task NestingLimitKeepsSessionUsable()
    {
        const int depth = 5000;
        var snapshot = new Database().Current;
        var sql = $"SELECT {new string('(', depth)}1{new string(')', depth)}";
        var thrown = await Assert.That(async () => await SqlCriterionRows.ReadAsync(snapshot, sql)).Throws<FormatException>();
        await Assert.That(thrown!.Message).Contains("too complex");
        await Assert.That(await SqlCriterionRows.ReadAsync(snapshot, "SELECT 1")).IsEqualTo("1");
    }

    /// <summary>SQLFRONT-17 keeps arguments separate while a third execution is cancelled.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task ConcurrentExecutionsKeepArguments()
    {
        const int rounds = 64;
        var database = new Database();
        _ = await database.ExecuteSqlAsync("PREPARE p AS SELECT $1 AS x", CancellationToken.None);
        for (var round = 0; round < rounds; round++)
        {
            using var cancellation = new CancellationTokenSource();
            var first = Task.Run(() => SqlCriterionRows.ReadAsync(database.Current, "EXECUTE p(10)"));
            var cancelled = Task.Run(() => TryReadAsync(database, "EXECUTE p(30)", cancellation.Token));
            var second = Task.Run(() => SqlCriterionRows.ReadAsync(database.Current, "EXECUTE p(20)"));
            await cancellation.CancelAsync();
            await Assert.That(await first).IsEqualTo("10");
            await Assert.That(await second).IsEqualTo("20");
            await Assert.That(await cancelled is null or "30").IsTrue();
        }
    }

    /// <summary>AGGREGATE-10 observes one complete result after a transaction changes several rows.</summary>
    /// <param name="query">Direct or derived grouped query.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments(Leaders)]
    [Arguments("SELECT region, category, sum(v) AS total, row_number() OVER (PARTITION BY region ORDER BY sum(v) DESC, category) AS position "
        + "FROM sales GROUP BY ALL QUALIFY position = 1 ORDER BY region")]
    public async Task ObservedLeadersMatchBatch(string query)
    {
        const string updated = "n|b|8|1;s|b|7|1";
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(1));
        var database = new Database();
        _ = await database.ExecuteBatchAsync(
            "CREATE TABLE sales (region VARCHAR, category VARCHAR, v INTEGER); INSERT INTO sales VALUES ('n','a',2),('n','a',3),('n','b',4),('s','b',7)",
            deadline.Token);
        await using var watch = database.WatchAsync(deadline.Token).GetAsyncEnumerator();
        await Assert.That(await watch.MoveNextAsync()).IsTrue();
        var before = watch.Current;
        await Assert.That(await SqlCriterionRows.ReadAsync(before, query)).IsEqualTo("n|a|5|1;s|b|7|1");
        _ = await database.ExecuteBatchAsync("BEGIN; UPDATE sales SET v = 6 WHERE region = 'n' AND category = 'b'; UPDATE sales SET v = 8 WHERE v = 6; COMMIT", deadline.Token);
        await Assert.That(await watch.MoveNextAsync()).IsTrue();
        await Assert.That(watch.Current.Version).IsEqualTo(before.Version + 1);
        await Assert.That(await SqlCriterionRows.ReadAsync(watch.Current, query)).IsEqualTo(updated);
        var observed = await database.ObserveQuery(query, deadline.Token).Take(1).CollectArrayAsync();

        // Observed rows are immutable dictionaries, which do not keep the projection order.
        var cells = observed[0].Rows.Select(static row => $"{row["region"]}|{row["category"]}|{row["total"]}|{row["position"]}");
        await Assert.That(string.Join(';', cells)).IsEqualTo(updated);
    }

    /// <summary>AGGREGATE-10 ranks completed groups after an external sort and releases all runs.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ObservedLeadersAfterSpilledInput()
    {
        const string query = "SELECT region, category, sum(v) AS total, row_number() OVER (PARTITION BY region ORDER BY sum(v) DESC, category) AS position "
            + "FROM (SELECT region, category, v FROM sales ORDER BY v DESC) ordered_sales GROUP BY ALL QUALIFY position = 1 ORDER BY region";
        using var root = new TransferRoot();
        var database = root.Database;
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(1));
        var token = deadline.Token;
        var path = root.Path.Replace("'", "''", StringComparison.Ordinal);
        _ = await database.ExecuteBatchAsync(
            "CREATE TABLE sales (region VARCHAR, category VARCHAR, v INTEGER); INSERT INTO sales VALUES ('n','a',2),('n','a',3),('n','b',4),('s','b',7); "
            + "INSERT INTO sales SELECT 'n','a',0 FROM range(512); SET query_memory_bytes = 32768;",
            token);
        _ = await database.ExecuteSqlAsync($"SET query_spill_directory = '{path}'", token);
        await Assert.That(await SqlCriterionRows.ReadAsync(database.Current, query)).IsEqualTo("n|a|5|1;s|b|7|1");
        var plan = await database.Current.QuerySql($"EXPLAIN ANALYZE {query}", token).ToArrayAsync();
        var written = Array.Find(plan, static row => Equals(row["explain_key"], "spill_bytes_written"))!;
        await Assert.That(Convert.ToInt64(written["explain_value"], System.Globalization.CultureInfo.InvariantCulture)).IsGreaterThan(0L);
        _ = await database.ExecuteBatchAsync("BEGIN; UPDATE sales SET v = 8 WHERE region = 'n' AND category = 'b'; COMMIT", token);
        var observed = await database.ObserveQuery(query, token).Take(1).CollectArrayAsync();
        var cells = observed[0].Rows.Select(static row => $"{row["region"]}|{row["category"]}|{row["total"]}|{row["position"]}");
        var batch = await SqlCriterionRows.ReadAsync(database.Current, query);
        await Assert.That(batch).IsEqualTo("n|b|8|1;s|b|7|1");
        await Assert.That(string.Join(';', cells)).IsEqualTo(batch);
        await Assert.That(Directory.GetFileSystemEntries(root.Path)).IsEmpty();
    }

    /// <summary>AGGREGATE-10 stops a window while its ordering keys are being evaluated.</summary>
    /// <param name="grouping">Optional grouping stage.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("")]
    [Arguments(" GROUP BY i")]
    public async Task WindowOrderingObservesCancellation(string grouping)
    {
        const int stop = 3;
        var calls = 0;
        using var cancellation = new CancellationTokenSource();
        var function = ApplicationScalarFunction.Create<long, long>(
            "app_stop",
            value =>
            {
                calls++;
                if (calls == stop)
                {
                    cancellation.Cancel();
                }

                return value;
            },
            ScalarVolatility.Immutable);
        var database = new Database([new ApplicationScalarExtension("stopper", "1.0.0", [function])]);
        _ = await database.ExecuteSqlAsync("LOAD stopper", CancellationToken.None);
        await Assert.That(async () => await database.Current.QuerySql(
            $"SELECT i, row_number() OVER (ORDER BY app_stop(i) DESC) AS p FROM range(10) r(i){grouping}",
            cancellation.Token).ToArrayAsync()).Throws<OperationCanceledException>();
        await Assert.That(calls).IsEqualTo(stop);
    }

    /// <summary>Reads a query that may be cancelled at any point.</summary>
    /// <param name="database">Database that owns the prepared statement.</param>
    /// <param name="sql">Execution.</param>
    /// <param name="token">Cancellation.</param>
    /// <returns>Rows, or null after cancellation.</returns>
    private static async Task<string?> TryReadAsync(Database database, string sql, CancellationToken token)
    {
        try
        {
            return SqlCriterionRows.Format(await database.Current.QuerySql(sql, token).ToArrayAsync(token));
        }
        catch (OperationCanceledException)
        {
            return null;
        }
    }
}
