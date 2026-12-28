// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveUI.Primitives;

namespace ReactiveDB.Tests;

/// <summary>Checks interactive discovery, projection typing and catalog filters.</summary>
public sealed class SqlDescribeTests
{
    /// <summary>Table used by the catalog tests.</summary>
    private const string Stock = "stock";

    /// <summary>Mixed declarations with column and table constraints.</summary>
    private const string Create = "CREATE TABLE stock (id INT PRIMARY KEY, sku TEXT UNIQUE, qty INT NOT NULL DEFAULT 3, cost DECIMAL(8,2), UNIQUE(qty, cost))";

    /// <summary>Type label returned by DESCRIBE.</summary>
    private const string Type = "column_type";

    /// <summary>Key marker.</summary>
    private const string Key = "key";

    /// <summary>Canonical string type.</summary>
    private const string Text = "VARCHAR";

    /// <summary>Lists the embedded catalog and captured relation definitions without scanning rows.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ShowCatalog()
    {
        const string command = "SHOW ALL TABLES";
        const string names = "column_names";
        const string types = "column_types";
        var db = new Database();
        var token = CancellationToken.None;
        var empty = db.Current;
        var catalog = await empty.QuerySql("show databases;", token).SingleAsync(token);
        await Assert.That(catalog["database_name"]).IsEqualTo("reactivedb");
        _ = await db.ExecuteSqlAsync(Create, token);
        _ = await db.ExecuteSqlAsync("CREATE VIEW codes (product) AS SELECT sku FROM stock", token);
        await Assert.That(await empty.QuerySql(command, token).AnyAsync(token)).IsFalse();
        var rows = await db.Current.QuerySql(" show ALL tables ; ", token).ToArrayAsync(token);
        const int relations = 2;
        await Assert.That(rows.Length).IsEqualTo(relations);
        await Assert.That(rows[0]["database"]).IsEqualTo(catalog["database_name"]);
        await Assert.That(rows[0]["schema"]).IsEqualTo("main");
        await Assert.That(rows[0]["name"]).IsEqualTo("codes");
        await Assert.That((bool)rows[0]["temporary"]!).IsFalse();
        await Assert.That(((IReadOnlyList<string>)rows[0][names]!)[0]).IsEqualTo("product");
        await Assert.That(((IReadOnlyList<string?>)rows[0][types]!)[0]).IsEqualTo(Text);
        await Assert.That(rows[1]["name"]).IsEqualTo(Stock);
        await Assert.That(string.Join(",", (IReadOnlyList<string>)rows[1][names]!)).IsEqualTo("id,sku,qty,cost");
        await Assert.That(((IReadOnlyList<string?>)rows[1][types]!)[^1]).IsEqualTo("DECIMAL(8,2)");
        await Assert.That(async () => await db.Current.QuerySql("SHOW ALL TABLES extra", token).ToArrayAsync(token)).Throws<FormatException>();
    }

    /// <summary>Scopes name discovery to a visible catalog or schema.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ScopedTables()
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync(Create, token);
        foreach (var scope in new[] { "MAIN", "reactivedb", "ReactiveDB.main" })
        {
            var row = await db.Current.QuerySql($"SHOW TABLES FROM {scope}", token).SingleAsync(token);
            await Assert.That(row["name"]).IsEqualTo(Stock);
        }

        await Assert.That(await db.Current.QuerySql("SHOW TABLES FROM information_schema", token).AnyAsync(token)).IsFalse();
        await Assert.That(async () => await db.Current.QuerySql("SHOW TABLES FROM missing", token).ToArrayAsync(token)).Throws<KeyNotFoundException>();
    }

    /// <summary>Bare SHOW lists the same visible relations as SHOW TABLES.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task BareShow()
    {
        var db = new Database();
        var token = CancellationToken.None;
        var empty = db.Current;
        _ = await db.ExecuteSqlAsync(Create, token);
        _ = await db.ExecuteSqlAsync("CREATE VIEW products AS SELECT sku FROM stock", token);
        await Assert.That(await empty.QuerySql("SHOW", token).AnyAsync(token)).IsFalse();
        var rows = await db.Current.QuerySql(" show ; ", token).ToArrayAsync(token);
        const int expectedCount = 2;
        await Assert.That(rows.Length).IsEqualTo(expectedCount);
        await Assert.That(rows[0]["name"]).IsEqualTo("products");
        await Assert.That(rows[1]["name"]).IsEqualTo(Stock);
    }

    /// <summary>Schema discovery uses the same catalog as information_schema.</summary>
    /// <param name="sql">Discovery statement.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SHOW SCHEMAS")]
    [Arguments("show schemas from ReactiveDB;")]
    [Arguments("SHOW SCHEMAS FROM \"ReactiveDB\"")]
    public async Task Schemas(string sql)
    {
        var snapshot = new Database().Current;
        var token = CancellationToken.None;
        var rows = await snapshot.QuerySql(sql, token).ToArrayAsync(token);
        const int expectedCount = 2;
        await Assert.That(rows.Length).IsEqualTo(expectedCount);
        await Assert.That(rows[0]["schema_name"]).IsEqualTo("information_schema");
        await Assert.That(rows[1]["schema_name"]).IsEqualTo("main");
    }

    /// <summary>Rejects malformed schema listings before enumeration.</summary>
    /// <param name="sql">Invalid statement.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SHOW SCHEMAS FROM")]
    [Arguments("SHOW SCHEMAS FROM reactiveDB.main")]
    [Arguments("SHOW SCHEMAS FROM \"reactivedb")]
    [Arguments("SHOW SCHEMAS FROM \"\"")]
    public async Task InvalidSchemaListing(string sql) =>
        await Assert.That(() => new Database().Current.QuerySql(sql, CancellationToken.None)).Throws<FormatException>();

    /// <summary>Reports a decoded unknown database rather than failing to parse its spelling.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task UnknownSchemaDatabase()
    {
        const string sql = "SHOW SCHEMAS FROM \"other.db\"\"name\"";
        var error = await Assert.That(static () => new Database().Current.QuerySql(sql, CancellationToken.None)).Throws<KeyNotFoundException>();
        await Assert.That(error?.Message ?? string.Empty).Contains("other.db\"name");
    }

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
        await Assert.That(names[1]["name"]).IsEqualTo(Stock);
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
        await Assert.That(rows[1][Type]).IsEqualTo("INTEGER");
        _ = await db.ExecuteSqlAsync("CREATE VIEW constants AS SELECT 1 AS number", token);
        _ = await db.ExecuteSqlAsync("CREATE VIEW pairs AS SELECT a.id AS n FROM stock a JOIN stock b ON a.id = b.id", token);
        var projected = await db.Current.QuerySql("SHOW constants", token).ToArrayAsync(token);
        await Assert.That(projected[0][Type]).IsEqualTo("INTEGER");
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
