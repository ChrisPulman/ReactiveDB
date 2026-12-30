// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks atomic failure of writes to tuple and union columns.</summary>
public sealed class SqlTaggedRollbackTests
{
    /// <summary>A duplicate key in a well-typed second row rolls back both nested writes.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task LaterConstraintPreservesSnapshot()
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync("CREATE TABLE items (id INTEGER PRIMARY KEY, pair TUPLE(INTEGER, VARCHAR), choice UNION(i INTEGER, s VARCHAR))", token);
        _ = await db.ExecuteSqlAsync("INSERT INTO items VALUES (1, ROW(1, 'original'), union_value(s := 'saved'))", token);
        var before = db.Current;
        const string sql = "INSERT INTO items VALUES (2, ROW(2, 'first'), union_value(i := 2)), (1, ROW(3, 'second'), union_value(s := 'changed'))";
        await Assert.That(async () => await db.ExecuteSqlAsync(sql, token)).Throws<InvalidOperationException>();
        await Assert.That(db.Current).IsSameReferenceAs(before);
        var rows = await db.Current.QuerySql("SELECT id, pair[1] AS n, pair[2] AS label, union_tag(choice) AS tag, union_extract(choice,'s') AS val FROM items", token).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0]["id"]).IsEqualTo(1);
        await Assert.That(rows[0]["n"]).IsEqualTo(1);
        await Assert.That(rows[0]["label"]).IsEqualTo("original");
        await Assert.That(rows[0]["tag"]).IsEqualTo("s");
        await Assert.That(rows[0]["val"]).IsEqualTo("saved");
    }

    /// <summary>Rejects a later malformed value without publishing earlier changes.</summary>
    /// <param name="sql">The invalid SQL statement.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("INSERT INTO items VALUES (2, ROW(2, 'valid'), union_value(i := 2)), (3, ROW(3), union_value(i := 3))")]
    [Arguments("INSERT INTO items VALUES (2, ROW(2, 'valid'), union_value(i := 2)), (3, ROW(3, 'bad'), union_value(missing := 3))")]
    [Arguments("UPDATE items SET pair = ROW('not an integer', 'changed') WHERE id = 1")]
    public async Task InvalidWritePreservesSnapshot(string sql)
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE items (id INTEGER PRIMARY KEY, pair TUPLE(INTEGER, VARCHAR), choice UNION(i INTEGER, s VARCHAR))", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("INSERT INTO items VALUES (1, ROW(1, 'original'), union_value(s := 'original'))", CancellationToken.None);
        var snapshot = db.Current;

        await Assert.That(async () => await db.ExecuteSqlAsync(sql, CancellationToken.None)).Throws<FormatException>();
        await Assert.That(db.Current).IsSameReferenceAs(snapshot);
        var rows = await db.Current.QuerySql("SELECT id FROM items", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0]["id"]).IsEqualTo(1);
    }
}
