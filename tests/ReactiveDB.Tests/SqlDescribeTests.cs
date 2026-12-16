// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveUI.Primitives;

namespace ReactiveDB.Tests;

/// <summary>Checks interactive discovery, projection typing and catalog filters.</summary>
public sealed class SqlDescribeTests
{
    /// <summary>Mixed declarations with column and table constraints.</summary>
    private const string Create = "CREATE TABLE stock (id INT PRIMARY KEY, sku TEXT UNIQUE, qty INT NOT NULL DEFAULT 3, cost DECIMAL(8,2), UNIQUE(qty, cost))";

    /// <summary>Type label returned by DESCRIBE.</summary>
    private const string Type = "column_type";

    /// <summary>Key marker.</summary>
    private const string Key = "key";

    /// <summary>Canonical string type.</summary>
    private const string Text = "VARCHAR";

    /// <summary>Lists SQL tables and inspects individual constraints in declaration order.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task TableDescription()
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync(Create, token);
        _ = await db.ExecuteSqlAsync("CREATE VIEW codes (product) AS SELECT sku FROM stock", token);
        var names = await db.Current.QuerySql("show tables;", token).ToSignal().CollectArrayAsync();
        await Assert.That(names[0]["name"]).IsEqualTo("codes");
        await Assert.That(names[1]["name"]).IsEqualTo("stock");
        var fields = await db.Current.QuerySql("DESCRIBE stock", token).ToArrayAsync(token);
        const int quantity = 2;
        const int cost = 3;
        await Assert.That(fields[0][Key]).IsEqualTo("PRI");
        await Assert.That(fields[0]["null"]).IsEqualTo("NO");
        await Assert.That(fields[1][Key]).IsEqualTo("UNI");
        await Assert.That(fields[1]["null"]).IsEqualTo("YES");
        await Assert.That(fields[quantity]["default"]).IsEqualTo("3");
        await Assert.That(fields[quantity][Key]).IsNull();
        await Assert.That(fields[cost][Type]).IsEqualTo("DECIMAL(8,2)");
        var view = await db.Current.QuerySql("DESC codes", token).ToArrayAsync(token);
        await Assert.That(view[0]["column_name"]).IsEqualTo("product");
        await Assert.That(view[0][Type]).IsEqualTo(Text);
        var columns = await db.Current.QuerySql("SELECT data_type FROM information_schema.columns WHERE table_name = 'codes'", token).ToArrayAsync(token);
        await Assert.That(columns[0]["data_type"]).IsEqualTo(Text);
    }

    /// <summary>Checks query schema without evaluating expressions or touching stored rows.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ProjectionDescription()
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync(Create, token);
        var rows = await db.Current.QuerySql("DESCRIBE SELECT sku AS code, qty + 1 AS adjusted FROM stock", token).ToArrayAsync(token);
        await Assert.That(rows[0][Type]).IsEqualTo(Text);
        await Assert.That(rows[1][Type]).IsNull();
        _ = await db.ExecuteSqlAsync("CREATE VIEW constants AS SELECT 1 AS number", token);
        _ = await db.ExecuteSqlAsync("CREATE VIEW pairs AS SELECT a.id AS n FROM stock a JOIN stock b ON a.id = b.id", token);
        var projected = await db.Current.QuerySql("SHOW constants", token).ToArrayAsync(token);
        await Assert.That(projected[0][Type]).IsNull();
        var all = await db.Current.QuerySql("SELECT * FROM information_schema.columns WHERE table_name <> 'stock'", token).ToArrayAsync(token);
        const int count = 2;
        await Assert.That(all.Length).IsEqualTo(count);
        await Assert.That(async () => await db.Current.QuerySql("DESCRIBE stock extra", token).ToArrayAsync()).Throws<FormatException>();
    }

    /// <summary>Table functions are not physical tables when resolving a view description.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task GeneratedSource()
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync("CREATE VIEW generated AS SELECT i FROM range(3) t(i)", token);
        var fields = await db.Current.QuerySql("DESCRIBE generated", token).ToArrayAsync(token);
        await Assert.That(fields[0]["column_name"]).IsEqualTo("i");
        await Assert.That(fields[0][Type]).IsNull();
    }

    /// <summary>Metadata views read recovered schema definitions and preserve referenced table spelling.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RecoveredMetadata()
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var path = Path.Combine(directory.FullName, "catalog.dbrx");
            var token = CancellationToken.None;
            await using (var file = await DatabaseFile.OpenAsync(path, new(), token))
            {
                _ = await file.ExecuteSqlAsync("CREATE TABLE Parent (id INT PRIMARY KEY)", token);
                _ = await file.ExecuteSqlAsync("CREATE TABLE child (id INT REFERENCES parent)", token);
                _ = await file.ExecuteSqlAsync("CREATE VIEW targets AS SELECT unique_constraint_name AS target FROM information_schema.referential_constraints", token);
                await file.CheckpointAsync(token);
                _ = await file.ExecuteSqlAsync("ALTER TABLE child ADD COLUMN note TEXT", token);
            }

            await using var reopened = await DatabaseFile.OpenAsync(path, new(), token);
            var targets = await reopened.Current.QuerySql("SELECT target FROM targets", token).ToArrayAsync(token);
            await Assert.That(targets[0]["target"]).IsEqualTo("Parent_id_pkey");
            var columns = await reopened.Current.QuerySql("DESCRIBE child", token).ToArrayAsync(token);
            await Assert.That(columns[1][Type]).IsEqualTo(Text);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    /// <summary>Preserves ordinary text equality on a case-insensitive catalog lookup.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ExactName()
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync(Create, token);
        var none = await db.Current.QuerySql("SELECT * FROM information_schema.columns WHERE table_name = 'STOCK'", token).ToArrayAsync(token);
        await Assert.That(none).IsEmpty();
        var fields = await db.Current.QuerySql("SELECT columns.column_name FROM information_schema.columns WHERE columns.table_name = 'stock'", token).ToArrayAsync(token);
        const int count = 4;
        await Assert.That(fields.Length).IsEqualTo(count);
        var chars = await db.Current.QuerySql("SELECT * FROM information_schema.character_sets", token).ToArrayAsync(token);
        await Assert.That(chars[0]["character_set_name"]).IsEqualTo("UTF8");
    }
}
