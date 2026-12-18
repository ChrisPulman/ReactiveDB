// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Immutable;

namespace ReactiveDB.Tests;

/// <summary>Verifies statement-local immutable activation visibility.</summary>
public sealed class StatementActivationTests
{
    /// <summary>Static engine contract version.</summary>
    private const string Version = "1.0.0";

    /// <summary>Rejects unactivated functions and keeps installations scoped to their database.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Isolation()
    {
        var disabled = Snapshot();
        var loaded = await LoadedAsync();
        var installed = Snapshot();
        _ = await installed.Extensions!.Dispatcher.TryExecuteAsync("INSTALL spatial", CancellationToken.None);
        foreach (var snapshot in new[] { disabled, installed, new Database().Current })
        {
            await Assert.That(() => snapshot.QuerySql("SELECT ST_X(ST_Point(1,2))", CancellationToken.None)).Throws<FormatException>();
        }

        await CheckAsync(loaded, "SELECT ST_X(ST_Point(1,2)) AS x", 1D);
        await CheckAsync(loaded, "SELECT ABS(-1) AS x", 1);
        await Assert.That(static () => new DatabaseExtensions(null!)).Throws<ArgumentNullException>();
    }

    /// <summary>Rejects a forged capability key without executing its accessor.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task ForgedCapability()
    {
        var columns = new Dictionary<string, Func<int, object?>> { ["\0spatial"] = static _ => throw new InvalidOperationException() };
        await Assert.That(SqlStatementBindings.Bind("ST_POINT", [], columns)).IsNull();
        var bindings = new SqlStatementBindings();
        bindings.Map(columns);
        await Assert.That(columns["\0spatial"](0)).IsSameReferenceAs(bindings);
        await Assert.That(SqlStatementBindings.Capture(columns)).IsSameReferenceAs(bindings);
    }

    /// <summary>Preserves captured activation during repeated and concurrent nested executions.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task NestedAndRepeated()
    {
        var snapshot = await LoadedAsync();
        foreach (var sql in new[]
        {
            "WITH t AS (SELECT ST_Point(1,2) AS p) SELECT ST_X(p) AS x FROM t",
            "WITH t AS (SELECT ST_Point(1,2) AS p) SELECT ST_X(a.p) AS x FROM t a JOIN t b ON ST_Y(a.p)=ST_Y(b.p)",
            "SELECT (SELECT ST_X(ST_Point(1,2))) AS x",
            "SELECT ST_X(p) AS x FROM (VALUES (ST_Point(1,2))) t(p)",
            "SELECT ST_X(ST_Point(SUM(i),2)) AS x FROM (VALUES (1)) t(i)",
            "SELECT list_extract(list_transform([1], i -> ST_X(ST_Point(i,2))),1) AS x",
            "SELECT ST_X(ST_Point(i,2)) AS x FROM (SELECT 1 AS i) t WHERE ST_Y(ST_Point(i,2))=2",
            "SELECT ST_X(ST_Point(i,2)) AS x FROM (VALUES (1)) t(i) UNION SELECT 1.0 AS x ORDER BY x",
        })
        {
            await CheckAsync(snapshot, sql, 1D);
        }

        var query = snapshot.QuerySql("WITH t AS MATERIALIZED (SELECT ST_Point(1,2) AS p) SELECT ST_X(p) AS x FROM t", CancellationToken.None);
        var reads = await Task.WhenAll(query.ToArrayAsync().AsTask(), query.ToArrayAsync().AsTask());
        foreach (var rows in reads)
        {
            await Assert.That(rows.Length).IsEqualTo(1);
            await Assert.That(rows[0]["x"]).IsEqualTo(1D);
        }

        await snapshot.Extensions!.Dispatcher.DisposeAsync();
        await Assert.That((await query.ToArrayAsync())[0]["x"]).IsEqualTo(1D);
        await Assert.That(() => snapshot.QuerySql("SELECT ST_Point(1,2)", CancellationToken.None)).Throws<FormatException>();
    }

    /// <summary>Preserves activation for plan and schema inspection.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Inspect()
    {
        var loaded = await LoadedAsync();
        foreach (var prefix in new[] { "EXPLAIN", "EXPLAIN ANALYZE", "DESCRIBE" })
        {
            var sql = $"{prefix} SELECT ST_X(ST_Point(1,2)) AS x";
            var query = loaded.QuerySql(sql, CancellationToken.None);
            await Assert.That((await query.ToArrayAsync()).Length).IsGreaterThan(0);
            await Assert.That((await query.ToArrayAsync()).Length).IsGreaterThan(0);
            await Assert.That(() => new Database().Current.QuerySql(sql, CancellationToken.None)).Throws<FormatException>();
        }
    }

    /// <summary>Checks spatial visibility and sequence rollback in the returning query path.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task SequenceProjection()
    {
        const string create = "CREATE SEQUENCE s START 1";
        const string query = "SELECT nextval('s') AS id, ST_X(ST_Point(1,2)) AS x FROM range(1)";
        var plain = new DatabaseTransaction(new DatabaseSnapshot(0, ImmutableDictionary<string, ITableState>.Empty), false);
        _ = await plain.ExecuteSqlAsync(create, CancellationToken.None);
        await Assert.That(async () => await plain.ExecuteReturningAsync(query, CancellationToken.None)).Throws<FormatException>();
        var first = await plain.ExecuteReturningAsync("SELECT nextval('s') AS id FROM range(1)", CancellationToken.None);
        await Assert.That(first[0]["id"]).IsEqualTo(1L);

        var snapshot = await LoadedAsync();
        await using var dispatcher = snapshot.Extensions!.Dispatcher.ConfigureAwait(false);
        var active = new DatabaseTransaction(snapshot, false);
        _ = await active.ExecuteSqlAsync(create, CancellationToken.None);
        var rows = await active.ExecuteReturningAsync(query, CancellationToken.None);
        await Assert.That(rows.Count).IsEqualTo(1);
        await Assert.That(rows[0]["id"]).IsEqualTo(1L);
        await Assert.That(rows[0]["x"]).IsEqualTo(1D);
    }

    /// <summary>Retains service ownership across transactions and dynamically discovered schemas.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task DeferredAndTransaction()
    {
        var snapshot = await LoadedAsync();
        var transaction = new DatabaseTransaction(snapshot, false);
        _ = await transaction.ExecuteSqlAsync("CREATE TABLE points(i INTEGER)", CancellationToken.None);
        _ = await transaction.ExecuteSqlAsync("INSERT INTO points VALUES (1)", CancellationToken.None);
        _ = await transaction.ExecuteSqlAsync("CREATE VIEW coordinates AS SELECT ST_X(ST_Point(i,2)) AS x FROM points", CancellationToken.None);
        _ = await transaction.ExecuteSqlAsync("CREATE VIEW passthrough AS SELECT * FROM points", CancellationToken.None);
        _ = await transaction.ExecuteSqlAsync("CREATE TABLE scratch(i INTEGER)", CancellationToken.None);
        _ = await transaction.ExecuteSqlAsync("WITH t AS (SELECT ST_X(ST_Point(1,2)) AS x) INSERT INTO scratch SELECT x FROM t", CancellationToken.None);
        var frozen = transaction.Freeze();
        await Assert.That(ReferenceEquals(snapshot.Extensions, frozen.Extensions)).IsTrue();
        await Assert.That((await transaction.QuerySql("SELECT ST_X(ST_Point(i,2)) AS x FROM points", CancellationToken.None).ToArrayAsync())[0]["x"]).IsEqualTo(1D);
        await CheckAsync(frozen, "SELECT ST_X(ST_Point(i,2)) AS x FROM points", 1D);
        await CheckAsync(frozen, "SELECT * FROM coordinates", 1D);
        await CheckAsync(frozen, "SELECT ST_X(ST_Point(i,2)) AS x FROM passthrough", 1D);
        await CheckAsync(frozen, "WITH t AS (SELECT ST_X(ST_Point(1,2)) AS x) SELECT * FROM t", 1D);
        const string sql = "SELECT ST_X(ST_Point(v,2)) AS x FROM (PIVOT (SELECT 'k' AS label, 1 AS v) ON label USING SUM(v)) t(v)";
        await CheckAsync(snapshot, sql, 1D);
        var query = snapshot.QuerySql(sql, CancellationToken.None);
        await snapshot.Extensions!.Dispatcher.DisposeAsync();
        await Assert.That((await query.ToArrayAsync())[0]["x"]).IsEqualTo(1D);
        await Assert.That((await query.ToArrayAsync())[0]["x"]).IsEqualTo(1D);
    }

    /// <summary>Creates an explicitly activated test snapshot.</summary>
    /// <returns>Loaded snapshot.</returns>
    internal static async Task<DatabaseSnapshot> LoadedAsync()
    {
        var snapshot = Snapshot();
        _ = await snapshot.Extensions!.Dispatcher.TryExecuteAsync("LOAD spatial", CancellationToken.None);
        return snapshot;
    }

    /// <summary>Creates an isolated database lifetime without activating factories.</summary>
    /// <returns>Inactive snapshot.</returns>
    private static DatabaseSnapshot Snapshot()
    {
        var descriptor = new StaticExtensionDescriptor<object, SqlStatementBindings>("spatial", Version, (Version, Version), [], [], ([], [], []), static _ => new());
        var dispatcher = new StaticExtensionCommandDispatcher<object, SqlStatementBindings>(
            new([descriptor]),
            Version,
            static (entry, _) => ValueTask.FromResult(entry.Factory(new())),
            static _ => ValueTask.CompletedTask);
        return new(0, ImmutableDictionary<string, ITableState>.Empty) { Extensions = new(dispatcher) };
    }

    /// <summary>Enumerates a statement twice and verifies its sole visible cell.</summary>
    /// <param name="snapshot">Captured database.</param>
    /// <param name="sql">Statement.</param>
    /// <param name="expected">Expected sole value.</param>
    /// <returns>Completion.</returns>
    private static async Task CheckAsync(DatabaseSnapshot snapshot, string sql, object expected)
    {
        var query = snapshot.QuerySql(sql, CancellationToken.None);
        const int passes = 2;
        for (var pass = 0; pass < passes; pass++)
        {
            var rows = await query.ToArrayAsync();
            await Assert.That(rows.Length).IsEqualTo(1);
            var row = rows[0];
            await Assert.That(row.Count).IsEqualTo(1);
            await Assert.That(Convert.ToDouble(row["x"])).IsEqualTo(Convert.ToDouble(expected));
        }
    }
}
