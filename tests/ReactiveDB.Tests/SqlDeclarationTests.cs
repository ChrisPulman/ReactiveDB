// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Validates dynamic schemas, conversions and query-derived tables.</summary>
public sealed class SqlDeclarationTests
{
    /// <summary>Expected copied rows.</summary>
    private const int Two = 2;

    /// <summary>Rejects invalid declarations without changing the catalog.</summary>
    /// <param name="sql">Invalid statement.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("CREATE TABLE bad (incomplete)")]
    [Arguments("CREATE TABLE bad (a INTEGER, A VARCHAR)")]
    [Arguments("CREATE TABLE bad (a INTEGER PRIMARY KEY, b INTEGER PRIMARY KEY)")]
    [Arguments("CREATE TABLE bad (a INTEGER PRIMARY KEY PRIMARY KEY)")]
    [Arguments("CREATE TABLE bad (a INTEGER NOT NULL NOT NULL)")]
    [Arguments("CREATE TABLE bad (a INTEGER DEFAULT 1 DEFAULT 2)")]
    [Arguments("CREATE TABLE bad (a INTEGER, PRIMARY KEY (b))")]
    [Arguments("CREATE TABLE bad (a INTEGER, PRIMARY KEY (a, A))")]
    [Arguments("CREATE TABLE bad (a INTEGER(4))")]
    [Arguments("CREATE TABLE bad (a DECIMAL(4,5))")]
    [Arguments("CREATE TABLE bad (a INTEGER DEFAULT 'bad')")]
    [Arguments("CREATE OR REPLACE TABLE IF NOT EXISTS bad (a INTEGER)")]
    [Arguments("CREATE TABLE bad AS SELECT 1 + 1")]
    [Arguments("CREATE TABLE bad AS SELECT [1,[2]] AS mixed")]
    [Arguments("CREATE TABLE bad AS VALUES ('a'), (1)")]
    [Arguments("CREATE TABLE bad AS VALUES (1), ('a')")]
    [Arguments("CREATE TABLE bad AS SELECT [[2],1] AS mixed")]
    [Arguments("CREATE TABLE bad (k INT[] PRIMARY KEY)")]
    [Arguments("CREATE TABLE bad (k VARCHAR[] UNIQUE)")]
    public async Task InvalidDefinition(string sql)
    {
        var db = new Database();
        var before = db.Current;
        await Assert.That(async () => await db.ExecuteSqlAsync(sql, CancellationToken.None)).Throws<FormatException>();
        await Assert.That(db.Current).IsSameReferenceAs(before);
    }

    /// <summary>Defaults apply only to omitted columns and retain their converted types.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task DefaultsAndTypes()
    {
        var db = new Database();
        const string create = "CREATE TABLE ledger (id INT PRIMARY KEY, note TEXT DEFAULT 'it''s, fine; yes', amount NUMERIC(5,2) NOT NULL DEFAULT 1.456, "
            + "quantity DECIMAL(6) DEFAULT -2, balance DECIMAL DEFAULT 1.2, active BOOLEAN DEFAULT TRUE, optional TEXT DEFAULT NULL)";
        _ = await db.ExecuteSqlAsync(create, CancellationToken.None);
        await Assert.That(async () => await db.ExecuteSqlAsync(create, CancellationToken.None)).Throws<InvalidOperationException>();
        var rows = await db.ExecuteReturningAsync("INSERT INTO ledger (id) VALUES (1) RETURNING *", CancellationToken.None);
        const decimal rounded = 1.46M;
        const decimal balance = 1.2M;
        await Assert.That(rows[0]["amount"]).IsEqualTo(rounded);
        await Assert.That(rows[0]["note"]).IsEqualTo("it's, fine; yes");
        await Assert.That(rows[0]["quantity"]).IsEqualTo(-(decimal)Two);
        await Assert.That(rows[0]["balance"]).IsEqualTo(balance);
        await Assert.That((bool)rows[0]["active"]!).IsTrue();
        await Assert.That(rows[0]["optional"]).IsNull();
        var explicitNull = await db.ExecuteReturningAsync("INSERT INTO ledger (id, note) VALUES (2, NULL) RETURNING note", CancellationToken.None);
        await Assert.That(explicitNull[0]["note"]).IsNull();
        var before = db.Current;
        await Assert.That(async () => await db.ExecuteSqlAsync("INSERT INTO ledger (id) VALUES (NULL)", CancellationToken.None)).Throws<InvalidOperationException>();
        await Assert.That(async () => await db.ExecuteSqlAsync("UPDATE ledger SET amount = 1000", CancellationToken.None)).Throws<FormatException>();
        await Assert.That(db.Current).IsSameReferenceAs(before);
    }

    /// <summary>Copies a staged query and replaces a table using the original snapshot.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task CreateFromQuery()
    {
        var db = new Database();
        _ = await db.WriteAsync(
            static async (tx, token) =>
            {
                var created = await tx.ExecuteSqlAsync("CREATE TABLE src AS SELECT i AS id, 'value' AS label FROM range(2) t(i)", token);
                await Assert.That(created).IsEqualTo((long)Two);
                _ = await tx.ExecuteSqlAsync("CREATE TABLE copy AS SELECT * FROM src", token);
                _ = await tx.ExecuteSqlAsync("CREATE OR REPLACE TABLE src AS SELECT id + 1 AS id FROM src", token);
                _ = await tx.ExecuteSqlAsync("DROP TABLE IF EXISTS copy", token);
                _ = await tx.ExecuteSqlAsync("CREATE TABLE copy AS SELECT * FROM src WHERE id = 0", token);
            },
            CancellationToken.None);

        var rows = await db.Current.QuerySql("SELECT id FROM src ORDER BY id", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows[0]["id"]).IsEqualTo(1L);
        await Assert.That(rows[1]["id"]).IsEqualTo((long)Two);
        await Assert.That(await db.ExecuteSqlAsync("INSERT INTO copy VALUES (1)", CancellationToken.None)).IsEqualTo(1L);
        var before = db.Current;
        await Assert.That(async () => await db.ExecuteSqlAsync("CREATE OR REPLACE TABLE src AS SELECT CAST('bad' AS INT) AS id", CancellationToken.None)).Throws<FormatException>();
        await Assert.That(db.Current).IsSameReferenceAs(before);
    }

    /// <summary>Checks that empty copies retain column types without inheriting constraints.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task CopyEmptySchema()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE src (id BIGINT PRIMARY KEY, label VARCHAR NOT NULL, price DECIMAL(5,2))", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("CREATE TABLE dst AS SELECT src.id, label AS name, price FROM src LIMIT 0", CancellationToken.None);
        var rows = await db.ExecuteReturningAsync("INSERT INTO dst VALUES (1, 'copy', 1.239), (1, NULL, NULL) RETURNING *", CancellationToken.None);
        const decimal rounded = 1.24M;
        await Assert.That(rows[0]["id"]).IsEqualTo(1L);
        await Assert.That(rows[0]["name"]).IsEqualTo("copy");
        await Assert.That(rows[0]["price"]).IsEqualTo(rounded);
        await Assert.That(rows[1]["name"]).IsNull();
    }

    /// <summary>Inserts the full set of defaults and rejects incompatible mappings.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task DefaultValues()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE notes (id INTEGER PRIMARY KEY DEFAULT 1, label TEXT DEFAULT 'draft')", CancellationToken.None);
        var rows = await db.ExecuteReturningAsync("INSERT INTO notes DEFAULT VALUES RETURNING *", CancellationToken.None);
        await Assert.That(rows[0]["label"]).IsEqualTo("draft");
        await Assert.That(await db.ExecuteSqlAsync("INSERT INTO notes DEFAULT VALUES ON CONFLICT DO NOTHING", CancellationToken.None)).IsEqualTo(0L);
        await Assert.That(async () => await db.ExecuteSqlAsync("INSERT INTO notes (id) DEFAULT VALUES", CancellationToken.None)).Throws<FormatException>();
        await Assert.That(async () => await db.ExecuteSqlAsync("INSERT INTO notes BY NAME DEFAULT VALUES", CancellationToken.None)).Throws<FormatException>();
        _ = await db.WriteAsync(
            static (tx, token) =>
            {
                _ = tx.Create(new TableDefinition<int, int>("typed", static id => id));
                return ValueTask.CompletedTask;
            },
            CancellationToken.None);
        await Assert.That(async () => await db.ExecuteSqlAsync("INSERT INTO typed DEFAULT VALUES", CancellationToken.None)).Throws<FormatException>();
    }

    /// <summary>Finds a common type for mixed numeric columns without dropping nulls.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task MixedLiterals()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE v AS VALUES (1, 1.25, NULL), (2147483648, 2, NULL), (2.5, 1.345, NULL)", CancellationToken.None);
        var rows = await db.Current.QuerySql("SELECT * FROM v ORDER BY col0", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows[0]["col0"]).IsTypeOf<decimal>();
        await Assert.That(rows[0]["col1"]).IsTypeOf<decimal>();
        await Assert.That(rows[0]["col2"]).IsNull();
        const decimal expected = 1.345M;
        await Assert.That(rows[1]["col1"]).IsEqualTo(expected);
    }
}
