// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises reuse of point projection bindings across catalog and data versions.</summary>
public sealed class SqlPointCacheTests
{
    /// <summary>Projected field name.</summary>
    private const string Reading = "reading";

    /// <summary>Concurrent bindings of the same string keep each layout's key and column mapping.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ConcurrentLayouts()
    {
        var sql = new string("SELECT reading, id FROM t WHERE id = 7".ToCharArray());
        var first = new Database();
        var second = new Database();
        _ = await first.ExecuteSqlAsync("CREATE TABLE t (id BIGINT PRIMARY KEY, reading VARCHAR)", default);
        _ = await first.ExecuteSqlAsync("INSERT INTO t VALUES (7, 'alpha')", default);
        _ = await second.ExecuteSqlAsync("CREATE TABLE t (reading VARCHAR, id INTEGER PRIMARY KEY)", default);
        _ = await second.ExecuteSqlAsync("INSERT INTO t VALUES ('beta', 7)", default);

        const int readers = 64;
        const int layouts = 2;
        const int identifier = 7;
        var reads = new Task<IReadOnlyDictionary<string, object?>>[readers];
        for (var index = 0; index < reads.Length; index++)
        {
            var snapshot = index % layouts == 0 ? first.Current : second.Current;
            reads[index] = Task.Run(async () => await SqlPointProjection.Bind(snapshot, sql, default)!.SingleAsync());
        }

        var results = await Task.WhenAll(reads);
        for (var index = 0; index < results.Length; index++)
        {
            await Assert.That(results[index][Reading]).IsEqualTo(index % layouts == 0 ? "alpha" : "beta");
            await Assert.That(results[index]["id"]).IsEqualTo(index % layouts == 0 ? (object)(long)identifier : identifier);
        }
    }

    /// <summary>Reusing a layout binds each read to its own captured data version.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ReusedLayoutReadsCapturedRows()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (id INTEGER PRIMARY KEY, reading VARCHAR)", default);
        _ = await db.ExecuteSqlAsync("INSERT INTO t VALUES (7, 'before')", default);
        var sql = new string("SELECT reading FROM t WHERE id = 7".ToCharArray());
        var before = SqlPointProjection.Bind(db.Current, sql, default);
        await Assert.That(before).IsNotNull();
        _ = await db.ExecuteSqlAsync("UPDATE t SET reading = 'after' WHERE id = 7", default);
        var after = SqlPointProjection.Bind(db.Current, sql, default);
        await Assert.That(after).IsNotNull();

        var rows = await Task.WhenAll(before!.SingleAsync().AsTask(), after!.SingleAsync().AsTask());
        await Assert.That(rows[0][Reading]).IsEqualTo("before");
        await Assert.That(rows[1][Reading]).IsEqualTo("after");
    }

    /// <summary>Cached text falls back after a table is removed or replaced with an incompatible layout.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task RemovedAndRedefinedTableFallsBack()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (id INTEGER PRIMARY KEY, reading VARCHAR)", default);
        _ = await db.ExecuteSqlAsync("INSERT INTO t VALUES (7, 'original')", default);
        var sql = new string("SELECT reading FROM t WHERE id = 7".ToCharArray());
        var original = SqlPointProjection.Bind(db.Current, sql, default);
        await Assert.That(original).IsNotNull();
        _ = await db.ExecuteSqlAsync("DROP TABLE t", default);
        await Assert.That(SqlPointProjection.Bind(db.Current, sql, default) is null).IsTrue();
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (id INTEGER PRIMARY KEY, replacement VARCHAR)", default);
        await Assert.That(SqlPointProjection.Bind(db.Current, sql, default) is null).IsTrue();
        await Assert.That(async () => await db.Current.QuerySql(sql, default).ToArrayAsync()).Throws<ArgumentException>();
        await Assert.That((await original!.SingleAsync())[Reading]).IsEqualTo("original");
    }
}
