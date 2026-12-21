// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises SQL index catalog records.</summary>
public sealed class SqlNativeIndexesTests
{
    /// <summary>Checks empty catalogs and supported index kinds.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task CapturesAllIndexKinds()
    {
        var db = new Database();
        var token = CancellationToken.None;
        var empty = await db.Current.QuerySql("SELECT * FROM reactivedb_indexes()", token).ToArrayAsync(token);
        await Assert.That(empty.Length).IsEqualTo(0);
        _ = await db.ExecuteSqlAsync("CREATE TABLE items (id INT PRIMARY KEY, code TEXT UNIQUE, label TEXT)", token);
        _ = await db.ExecuteSqlAsync("CREATE INDEX labels ON items (label)", token);
        _ = await db.ExecuteSqlAsync("CREATE UNIQUE INDEX codes ON items (id, code)", token);
        var primary = await db.Current.QuerySql("SELECT expressions FROM reactivedb_indexes() WHERE is_primary = true", token).ToArrayAsync(token);
        await Assert.That(primary.Length).IsEqualTo(1);
        await Assert.That(primary[0]["expressions"]).IsEqualTo("id");
        var secondary = await db.Current.QuerySql("SELECT is_unique, expressions FROM reactivedb_indexes() WHERE index_name = 'labels'", token).ToArrayAsync(token);
        await Assert.That(secondary.Length).IsEqualTo(1);
        await Assert.That((bool)secondary[0]["is_unique"]!).IsFalse();
        await Assert.That(secondary[0]["expressions"]).IsEqualTo("label");
    }
}
