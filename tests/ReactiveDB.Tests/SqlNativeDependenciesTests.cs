// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises stored dependency edges.</summary>
public sealed class SqlNativeDependenciesTests
{
    /// <summary>Checks empty metadata and captured view and foreign key references.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task CapturedEdges()
    {
        var db = new Database();
        var token = CancellationToken.None;
        var empty = await db.Current.QuerySql("SELECT * FROM reactivedb_dependencies()", token).ToArrayAsync(token);
        await Assert.That(empty.Length).IsEqualTo(0);
        _ = await db.ExecuteSqlAsync("CREATE TABLE parent (id INT PRIMARY KEY)", token);
        _ = await db.ExecuteSqlAsync("CREATE TABLE child (id INT REFERENCES parent(id))", token);
        _ = await db.ExecuteSqlAsync("CREATE VIEW visible AS SELECT id FROM parent", token);
        var rows = await db.Current.QuerySql("SELECT * FROM reactivedb_dependencies() ORDER BY object_name", token).ToArrayAsync(token);
        const int expectedDependencies = 2;
        await Assert.That(rows.Length).IsEqualTo(expectedDependencies);
        await Assert.That(rows[0]["dependency_type"]).IsEqualTo("FOREIGN KEY");
        await Assert.That(rows[1]["dependency_type"]).IsEqualTo("VIEW");
        await Assert.That(rows[0]["referenced_object_oid"]).IsEqualTo(rows[1]["referenced_object_oid"]);
        await Assert.That(rows[0]["referenced_object_name"]).IsEqualTo("parent");
    }

    /// <summary>Ignores apparent references inside literals and constant view definitions.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task LiteralsDoNotCreateEdges()
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync("CREATE TABLE parent (id INT PRIMARY KEY)", token);
        _ = await db.ExecuteSqlAsync("CREATE VIEW literal_view AS SELECT 'FROM parent JOIN unknown_target' AS label", token);
        _ = await db.ExecuteSqlAsync("CREATE VIEW constant_view AS SELECT 1 AS value", token);
        var rows = await db.Current.QuerySql("SELECT * FROM reactivedb_dependencies()", token).ToArrayAsync(token);
        await Assert.That(rows.Length).IsEqualTo(0);
    }
}
