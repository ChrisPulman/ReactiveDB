// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises captured native constraint definitions.</summary>
public sealed class SqlNativeConstraintsTests
{
    /// <summary>Shared AllConstraints value.</summary>
    private const string AllConstraints = "SELECT * FROM reactivedb_constraints()";

    /// <summary>Checks empty catalogs and relations without constraints.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task EmptyAndUnconstrainedRelations()
    {
        var db = new Database();
        var token = CancellationToken.None;
        var empty = await db.Current.QuerySql(AllConstraints, token).ToArrayAsync(token);
        await Assert.That(empty.Length).IsEqualTo(0);
        _ = await db.ExecuteSqlAsync("CREATE TABLE plain (value INT)", token);
        var rows = await db.Current.QuerySql(AllConstraints, token).ToArrayAsync(token);
        await Assert.That(rows.Length).IsEqualTo(0);
    }

    /// <summary>Checks keys, predicates, null restrictions and foreign key targets.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task DeclaredConstraintsExposeColumnsAndTargets()
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync("CREATE TABLE parent (id INT PRIMARY KEY, code INT UNIQUE)", token);
        _ = await db.ExecuteSqlAsync("CREATE TABLE child (parent_id INT REFERENCES parent(id), amount INT NOT NULL CHECK (amount > 0))", token);
        _ = await db.ExecuteSqlAsync("CREATE TABLE plain (value INT)", token);
        var keys = await db.Current.QuerySql("SELECT * FROM reactivedb_constraints() WHERE constraint_type = 'PRIMARY KEY'", token).ToArrayAsync(token);
        await Assert.That(keys.Length).IsEqualTo(1);
        await Assert.That(keys[0]["database_name"]).IsEqualTo("reactivedb");
        await Assert.That(keys[0]["schema_name"]).IsEqualTo("main");
        await Assert.That(keys[0]["table_name"]).IsEqualTo("parent");
        await Assert.That(keys[0]["referenced_table"]).IsNull();
        await Assert.That(keys[0]["expression"]).IsNull();
        var unique = await db.Current.QuerySql("SELECT * FROM reactivedb_constraints() WHERE constraint_type = 'UNIQUE'", token).ToArrayAsync(token);
        await Assert.That(unique.Length).IsEqualTo(1);
        var references = await db.Current.QuerySql("SELECT * FROM reactivedb_constraints() WHERE constraint_type = 'FOREIGN KEY'", token).ToArrayAsync(token);
        await Assert.That(references.Length).IsEqualTo(1);
        await Assert.That(references[0]["referenced_table"]).IsEqualTo("parent");
        var checks = await db.Current.QuerySql("SELECT * FROM reactivedb_constraints() WHERE constraint_type = 'CHECK'", token).ToArrayAsync(token);
        const int minimumChecks = 2;
        await Assert.That(checks.Length).IsGreaterThanOrEqualTo(minimumChecks);
        foreach (var check in checks)
        {
            await Assert.That(check["expression"]).IsNotNull();
        }

        await Assert.That(async () => await db.Current.QuerySql(AllConstraints, new(true)).ToArrayAsync(new(true)))
            .Throws<OperationCanceledException>();
    }
}
