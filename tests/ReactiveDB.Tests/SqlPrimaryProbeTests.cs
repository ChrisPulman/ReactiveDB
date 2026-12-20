// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises point projections, their fallback boundary and snapshot isolation.</summary>
public sealed class SqlPrimaryProbeTests
{
    /// <summary>Projected measurement column.</summary>
    private const string ReadingColumn = "reading";

    /// <summary>Simple point reads keep the original snapshot and honor cancellation when re-enumerated.</summary>
    /// <param name="type">Primary key type.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("INTEGER")]
    [Arguments("BIGINT")]
    public async Task Snapshot(string type)
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync($"CREATE TABLE t (id {type} PRIMARY KEY, reading VARCHAR)", default);
        _ = await db.ExecuteSqlAsync("INSERT INTO t VALUES (-1, 'first')", default);
        const string sql = "SELECT ID, reading FROM t WHERE id = -1";
        using var query = new CancellationTokenSource();
        var original = db.Current.QuerySql(sql, query.Token);
        _ = await db.ExecuteSqlAsync("UPDATE t SET reading = 'second' WHERE id = -1", default);
        using var enumeration = new CancellationTokenSource();
        var row = await original.SingleAsync(enumeration.Token);
        await Assert.That(row["READING"]).IsEqualTo("first");
        await Assert.That((await db.Current.QuerySql(sql, default).SingleAsync())[ReadingColumn]).IsEqualTo("second");
        var aliased = db.Current.QuerySql("SELECT reading AS v FROM t WHERE id = -1", query.Token);
        await Assert.That((await aliased.SingleAsync(enumeration.Token))["v"]).IsEqualTo("second");
        await enumeration.CancelAsync();
        await Assert.That(async () => await original.SingleAsync(enumeration.Token)).Throws<OperationCanceledException>();
        await Assert.That(await db.Current.QuerySql("SELECT reading FROM t WHERE id = 0", default).AnyAsync()).IsFalse();
        await Assert.That(await db.Current.QuerySql("SELECT reading FROM t WHERE id = -1 LIMIT 0", default).AnyAsync()).IsFalse();
        await Assert.That(await db.Current.QuerySql("SELECT reading FROM t WHERE id = -1 AND reading = 'first'", default).AnyAsync()).IsFalse();
    }

    /// <summary>Preserves full query planning when an integral primary key cannot identify the complete result.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task GeneralPlanning()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (id BIGINT PRIMARY KEY, i INTEGER)", default);
        _ = await db.ExecuteSqlAsync("CREATE TABLE names (id VARCHAR PRIMARY KEY)", default);
        _ = await db.ExecuteSqlAsync("CREATE TABLE unkeyed (id INTEGER)", default);
        foreach (var sql in new[]
        {
            "SELECT id FROM t WHERE id = 9223372036854775808",
            "SELECT id FROM t WHERE i = 1",
            "SELECT id FROM names WHERE id = 1",
            "SELECT id FROM unkeyed WHERE id = 1",
            "SELECT id FROM absent WHERE id = 1",
            "SELECT id FROM t WHERE id = 1 OR i = 2",
            "SELECT id FROM t WHERE id = 1 LIMIT 0",
        })
        {
            await Assert.That(SqlPointProjection.Bind(db.Current, sql, default) is null).IsTrue();
        }
    }

    /// <summary>Rebinds shared SQL text to each catalog's key and column positions.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task RebindsSharedText()
    {
        const string sql = "SELECT reading FROM t WHERE id = 7";
        var first = new Database();
        var second = new Database();
        _ = await first.ExecuteSqlAsync("CREATE TABLE t (id BIGINT PRIMARY KEY, reading VARCHAR)", default);
        _ = await first.ExecuteSqlAsync("INSERT INTO t VALUES (7, 'alpha')", default);
        _ = await second.ExecuteSqlAsync("CREATE TABLE t (reading VARCHAR, id INTEGER PRIMARY KEY)", default);
        _ = await second.ExecuteSqlAsync("INSERT INTO t VALUES ('beta', 7)", default);
        await Assert.That((await first.Current.QuerySql(sql, default).SingleAsync())[ReadingColumn]).IsEqualTo("alpha");
        await Assert.That((await second.Current.QuerySql(sql, default).SingleAsync())[ReadingColumn]).IsEqualTo("beta");
        var unkeyed = new Database();
        _ = await unkeyed.ExecuteSqlAsync("CREATE TABLE t (reading VARCHAR, id INTEGER)", default);
        await Assert.That(SqlPointProjection.Bind(unkeyed.Current, sql, default) is null).IsTrue();
    }

    /// <summary>Unresolved names and repeated projection labels keep ordinary binding errors.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task InvalidProjection()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (id INTEGER PRIMARY KEY)", default);
        await Assert.That(async () => await db.Current.QuerySql("SELECT missing FROM t WHERE id = 1", default).ToArrayAsync()).Throws<ArgumentException>();
        await Assert.That(async () => await db.Current.QuerySql("SELECT id, id FROM t WHERE id = 1", default).ToArrayAsync()).Throws<FormatException>();
    }
}
