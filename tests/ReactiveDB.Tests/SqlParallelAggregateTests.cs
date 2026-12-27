// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB.Tests;

/// <summary>OPTIMIZER-09: parallel reductions merge worker states, including the states of empty input.</summary>
public sealed class SqlParallelAggregateTests
{
    /// <summary>Workers of the parallel mode.</summary>
    private const int Workers = 4;

    /// <summary>Largest accepted worker count.</summary>
    private const int MaximumWorkers = 16;

    /// <summary>Rows of one partial batch.</summary>
    private const int FewRows = 100;

    /// <summary>Rows of several morsels.</summary>
    private const int ManyRows = 20_000;

    /// <summary>Plan field of the merged worker states.</summary>
    private const string Merged = "aggregate_workers";

    /// <summary>Plan label of an unfiltered parallel reduction.</summary>
    private const string Parallel = "scan, parallel aggregate";

    /// <summary>Plan label of a filtered parallel reduction.</summary>
    private const string FilteredParallel = "scan, filter, parallel aggregate";

    /// <summary>Parallel aggregation over empty input returns zero and NULL after all worker states merged.</summary>
    /// <param name="setup">Rows to insert, or empty text for an empty table.</param>
    /// <param name="filter">Optional filter that rejects every row.</param>
    /// <param name="operators">Expected lowering.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("", "", Parallel)]
    [Arguments("INSERT INTO e SELECT i FROM range(20000) r(i)", " WHERE x < 0", FilteredParallel)]
    [Arguments("INSERT INTO e VALUES (1)", " WHERE x > 1", FilteredParallel)]
    public async Task EmptyInputUsesTheParallelPath(string setup, string filter, string operators)
    {
        var database = new Database();
        _ = await database.ExecuteBatchAsync($"CREATE TABLE e (x INTEGER); {setup}", CancellationToken.None);
        await SetWorkersAsync(database, Workers);
        var sql = $"SELECT COUNT(*) AS n, SUM(x) AS s FROM e{filter}";

        var rows = await database.Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0]["n"]).IsEqualTo(0L);
        await Assert.That(rows[0]["s"]).IsNull();

        await Assert.That(await SqlVectorizedFixture.PlanAsync(database, $"EXPLAIN {sql}", SqlVectorizedFixture.Vectorized)).IsEqualTo(operators);
        await Assert.That(await SqlVectorizedFixture.PlanAsync(database, $"EXPLAIN ANALYZE {sql}", Merged)).IsEqualTo(Workers.ToString(CultureInfo.InvariantCulture));
        var plan = await SqlExplainJsonFixture.ReadAsync(database, sql, true);
        await Assert.That(SqlExplainJsonFixture.Property(plan, 0, Merged)).IsEqualTo(Workers.ToString(CultureInfo.InvariantCulture));
    }

    /// <summary>Parallel results equal the serial results for partial, full and many morsels.</summary>
    /// <param name="rows">Generated rows.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(8192)]
    [Arguments(8193)]
    [Arguments(70_000)]
    public async Task ParallelEqualsSerial(int rows)
    {
        var database = await SqlVectorizedFixture.CreateAsync(rows);
        foreach (var sql in new[]
        {
            "SELECT COUNT(*), COUNT(a), SUM(a), AVG(a), MIN(a), MAX(a) FROM t",
            "SELECT SUM(b), AVG(b), MIN(b), MAX(b), COUNT(b) FROM t",
            "SELECT SUM(n), COUNT(n), MIN(n) FROM t",
            "SELECT COUNT(*), SUM(b) FROM t WHERE a > 10 AND g = 1",
            "SELECT COUNT(*) FROM t WHERE a < 0 HAVING COUNT(*) > 5",
        })
        {
            var expected = await SqlVectorizedFixture.RunAsync(database, sql, true, VectorExecution.Vector);
            await SetWorkersAsync(database, Workers);
            await Assert.That((sql, await SqlVectorizedFixture.RunAsync(database, sql, true, VectorExecution.Vector))).IsEqualTo((sql, expected));
            await Assert.That((sql, await SqlVectorizedFixture.PlanAsync(database, $"EXPLAIN {sql}", SqlVectorizedFixture.Vectorized))).IsEqualTo(
                (sql, (object?)(sql.Contains("WHERE", StringComparison.Ordinal) ? FilteredParallel : Parallel)));
            await SetWorkersAsync(database, 1);
        }
    }

    /// <summary>Order-dependent, retained and grouped states stay on one worker.</summary>
    /// <param name="sql">Aggregate query.</param>
    /// <param name="operators">Serial lowering.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT SUM(d) FROM t", SqlVectorizedFixture.Aggregate)]
    [Arguments("SELECT COUNT(DISTINCT a) FROM t", SqlVectorizedFixture.Aggregate)]
    [Arguments("SELECT MIN(s) FROM t", SqlVectorizedFixture.Aggregate)]
    [Arguments("SELECT COUNT(d) FROM t", SqlVectorizedFixture.Aggregate)]
    [Arguments("SELECT SUM(a) FILTER (WHERE a > 0) FROM t", SqlVectorizedFixture.LocalAggregate)]
    [Arguments("SELECT k, SUM(a) FROM t GROUP BY k", SqlVectorizedFixture.Grouped)]
    public async Task OtherShapesStaySerial(string sql, string operators)
    {
        var database = await SqlVectorizedFixture.CreateAsync(FewRows);
        await SetWorkersAsync(database, Workers);
        await Assert.That((sql, await SqlVectorizedFixture.PlanAsync(database, $"EXPLAIN {sql}", SqlVectorizedFixture.Vectorized))).IsEqualTo((sql, (object?)operators));
    }

    /// <summary>A finite byte budget keeps the serial path, because worker buffers are not charged.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FiniteBudgetStaysSerial()
    {
        var database = await SqlVectorizedFixture.CreateAsync(FewRows);
        await SetWorkersAsync(database, Workers);
        _ = await database.ExecuteSqlAsync("SET query_memory_bytes = 1048576", CancellationToken.None);
        var operators = await SqlVectorizedFixture.PlanAsync(database, "EXPLAIN SELECT SUM(a) FROM t", SqlVectorizedFixture.Vectorized);
        await Assert.That(operators).IsNotEqualTo(Parallel);
    }

    /// <summary>Cancellation and source failures leave the parallel loop without a result.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CancellationStopsTheReduction()
    {
        var database = await SqlVectorizedFixture.CreateAsync(ManyRows);
        await SetWorkersAsync(database, Workers);
        using var cancellation = new CancellationTokenSource();
        var pending = database.Current.QuerySql("SELECT SUM(b) FROM t", cancellation.Token);
        await cancellation.CancelAsync();
        await Assert.That(async () => await pending.ToArrayAsync()).Throws<OperationCanceledException>();
    }

    /// <summary>A source failure or a cancellation during the scan disposes the source and reaches the caller.</summary>
    /// <param name="cancel">Whether to cancel instead of failing.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task FailureDuringTheScanDisposesTheSource(bool cancel)
    {
        var layout = new SqlLayout("a INTEGER");
        var plan = new SqlVectorizedPlan(layout, VectorExecution.Vector);
        plan.Parallelize(SqlStatementLimits.Default with { AggregateWorkers = Workers });
        await Assert.That(plan.Workers).IsEqualTo(Workers);
        using var cancellation = new CancellationTokenSource();
        var disposed = 0;
        Func<Task> run = async () => _ = await plan.ExecuteParallelAsync(PullAsync(), cancellation.Token);
        if (cancel)
        {
            await Assert.That(run).Throws<OperationCanceledException>();
        }
        else
        {
            await Assert.That(run).Throws<InvalidOperationException>();
        }

        await Assert.That(disposed).IsEqualTo(1);

        async IAsyncEnumerable<SqlRecord> PullAsync()
        {
            try
            {
                yield return layout.Build([1], 0);
                if (!cancel)
                {
                    throw new InvalidOperationException("Source failure.");
                }

                await cancellation.CancelAsync();
                yield return layout.Build([1], 1);
            }
            finally
            {
                disposed++;
            }
        }
    }

    /// <summary>The setting is visible, resettable and limited to a small worker count.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SettingIsValidated()
    {
        var database = await SqlVectorizedFixture.CreateAsync(1);
        const string read = "SELECT current_setting('aggregate_workers') AS value";
        await SetWorkersAsync(database, MaximumWorkers);
        await Assert.That((await database.Current.QuerySql(read, CancellationToken.None).ToArrayAsync())[0]["value"]).IsEqualTo(MaximumWorkers);
        foreach (var value in new[] { "0", "17", "-1", "'4'" })
        {
            await Assert.That(async () => await database.ExecuteSqlAsync($"SET aggregate_workers = {value}", CancellationToken.None)).Throws<FormatException>();
        }

        _ = await database.ExecuteSqlAsync("RESET aggregate_workers", CancellationToken.None);
        await Assert.That((await database.Current.QuerySql(read, CancellationToken.None).ToArrayAsync())[0]["value"]).IsEqualTo(1);
        await Assert.That(await SqlVectorizedFixture.PlanAsync(database, "EXPLAIN SELECT SUM(a) FROM t", SqlVectorizedFixture.Vectorized)).IsEqualTo(SqlVectorizedFixture.Aggregate);
    }

    /// <summary>Selects the worker count.</summary>
    /// <param name="database">Database.</param>
    /// <param name="workers">Requested workers.</param>
    /// <returns>Completion.</returns>
    private static async Task SetWorkersAsync(Database database, int workers) =>
        _ = await database.ExecuteSqlAsync($"SET aggregate_workers = {workers.ToString(CultureInfo.InvariantCulture)}", CancellationToken.None);
}
