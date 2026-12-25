// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Microsoft.Data.Sqlite;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Tests.Data.Schema;

/// <summary>Checks the catalog of SQLite databases.</summary>
public sealed class SqliteCatalogTests
{
    /// <summary>Table that others refer to.</summary>
    private const string Customers = "customers";

    /// <summary>Name of the database file.</summary>
    private const string FileName = "sample.db";

    /// <summary>Tables created to check that the number of queries is constant.</summary>
    private const int ManyTables = 300;

    /// <summary>Results requested from a search.</summary>
    private const int SearchLimit = 20;

    /// <summary>Script with named and unnamed constraints, computed columns, partial indexes, odd names, a virtual table and a broken view.</summary>
    private const string Setup = """
        CREATE TABLE customers (id INTEGER PRIMARY KEY, code VARCHAR(20) NOT NULL DEFAULT 'it''s', price DECIMAL(10,2) CHECK (price > 0), "a b" TEXT,
          total AS (price * 2) STORED, CONSTRAINT code_key UNIQUE (code), CONSTRAINT odd CHECK (code <> '' AND price < 1000));
        CREATE TABLE orders (customer_id INTEGER, line INT, note, PRIMARY KEY (customer_id, line),
          CONSTRAINT to_customer FOREIGN KEY (customer_id) REFERENCES customers ON DELETE CASCADE) WITHOUT ROWID;
        CREATE TABLE "My ""t"" x" ([q r] INT PRIMARY KEY, `z` INT REFERENCES orders(line));
        CREATE INDEX ix ON customers (price DESC, lower(code)) WHERE price > 5;
        CREATE UNIQUE INDEX ux ON customers ("a b");
        CREATE VIEW v AS SELECT id, code || 'x' AS c FROM customers;
        CREATE TABLE gone (x INT);
        CREATE VIEW broken AS SELECT x FROM gone;
        DROP TABLE gone;
        CREATE TRIGGER t1 AFTER UPDATE OF code ON customers BEGIN UPDATE orders SET note = 1; END;
        CREATE VIRTUAL TABLE docs USING fts5(title, body);
        """;

    /// <summary>Tables and views follow the source directly, and shadow tables stay hidden.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ListsEverything()
    {
        using var directory = new TemporaryDirectory();
        var text = ProviderText.Sqlite(directory.File(FileName), true);
        await using var session = await OpenAsync(text, Setup);
        _ = await session.ExecuteAsync("DROP VIEW broken", CancellationToken.None);
        var catalog = SqliteCatalog.Create(CatalogRecord.From(SqliteLive.Connect(() => Extend(text))));
        await Assert.That(await CatalogText.TreeAsync(catalog, null)).IsEqualTo("""
            Table customers
              Column id | INTEGER [PrimaryKey]
              Column code | VARCHAR(20) [Required, Unique]
              Column price | DECIMAL(10,2)
              Column a b | TEXT
              Column total
              Folder Keys and checks | 4
                Key Primary key | id
                Key code_key | Unique: code
                Check price > 0 | Check
                Check odd | code <> '' AND price < 1000
              Folder Indexes | 2
                Index ix | price, lower(code) where price > 5
                Index ux | Unique: a b
              Folder Triggers | 1
                Trigger t1 | After update
            Table docs | Virtual table
              Column title
              Column body
            Table My "t" x
              Column q r | INT [PrimaryKey]
              Column z | INT [ForeignKey]
              Folder Keys and checks | 1
                Key Primary key | q r
              Folder Foreign keys | 1
                ForeignKey z → orders (line)
            Table orders
              Column customer_id | INTEGER [Required, PrimaryKey, ForeignKey]
              Column line | INT [Required, PrimaryKey]
              Column note
              Folder Keys and checks | 1
                Key Primary key | customer_id, line
              Folder Foreign keys | 1
                ForeignKey to_customer | customer_id → customers (id)
            View v
              Column id | INTEGER
              Column c
            Database temp
              Table scratch
                Column id | INTEGER
            Database extra
              Table far
                Column id | INTEGER [PrimaryKey]
                Folder Keys and checks | 1
                  Key Primary key | id
            """);
        await Assert.That(CatalogText.Items(await catalog.SearchAsync("extra.far", SearchLimit, CancellationToken.None))).IsEqualTo("Table extra.far");
    }

    /// <summary>One table and the whole database have the same complete definitions, even beside a broken view.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DescribesTables()
    {
        using var directory = new TemporaryDirectory();
        await using var session = await OpenAsync(ProviderText.Sqlite(directory.File(FileName), true), Setup);
        var catalog = session.Catalog;
        var tables = await catalog.DatabaseModelAsync(null, null, CancellationToken.None);
        await Assert.That(CatalogText.Describe(tables)).IsEqualTo("""
            View broken
            Table customers
              id: INTEGER identity
              code: VARCHAR(20) required default 'it''s'
              price: DECIMAL(10,2)
              a b: TEXT
              total:  computed price * 2
              primary key (id)
              unique code_key(code)
              check (price > 0)
              check odd(code <> '' AND price < 1000)
              index ix(price + lower(code)) where price > 5
              unique index ux(a b)
              trigger t1 AFTER UPDATE
            Table docs is VIRTUAL TABLE
              title: 
              body: 
            Table My "t" x
              q r: INT
              z: INT
              primary key (q r)
              foreign key (z) to orders(line)
            Table orders
              customer_id: INTEGER required
              line: INT required
              note: 
              primary key (customer_id, line)
              foreign key to_customer(customer_id) to customers(id) on delete CASCADE
            View v
              id: INTEGER
              c: 
            """);
        await Assert.That(tables[0].ReadOnlyReason).StartsWith("This view cannot be read.");
        await Assert.That(async () => await CatalogText.ChildrenAsync(catalog, tables[0].Item)).Throws<InvalidOperationException>();
        foreach (var table in tables)
        {
            var one = await catalog.DescribeAsync(table.Item, CancellationToken.None);
            await Assert.That(CatalogText.Describe(one)).IsEqualTo(CatalogText.Describe(table));
            await Assert.That(one.Definition).IsEqualTo(table.Definition);
        }

        await Assert.That(tables[1].Definition).EndsWith("WHERE price > 5;\nCREATE UNIQUE INDEX ux ON customers (\"a b\");");
    }

    /// <summary>A search finds tables before columns, and a dot selects the table.</summary>
    /// <param name="text">Typed text.</param>
    /// <param name="expected">Expected entries.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("CUST", "Table customers\nColumn orders.customer_id | INTEGER")]
    [Arguments("customers.co", "Column customers.code | VARCHAR(20)")]
    [Arguments("""my "t""", """Table My "t" x""")]
    [Arguments("%", "")]
    public async Task Searches(string text, string expected)
    {
        using var directory = new TemporaryDirectory();
        await using var session = await OpenAsync(ProviderText.Sqlite(directory.File(FileName), true), Setup);
        await Assert.That(CatalogText.Items(await session.Catalog.SearchAsync(text, SearchLimit, CancellationToken.None))).IsEqualTo(expected);
    }

    /// <summary>Views, triggers, foreign keys and parts of the same table are found before a change.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FindsDependents()
    {
        using var directory = new TemporaryDirectory();
        await using var session = await OpenAsync(ProviderText.Sqlite(directory.File(FileName), true), Setup);
        var catalog = session.Catalog;
        await Assert.That(CatalogText.Dependents(await catalog.DependentsAsync(new(CatalogKind.Table, Customers), CancellationToken.None))).IsEqualTo("""
            ForeignKey: Table orders | customer_id
            View: View v
            """);
        await Assert.That(CatalogText.Dependents(await catalog.DependentsAsync(new(CatalogKind.Table, "orders"), CancellationToken.None))).IsEqualTo("""
            ForeignKey: Table My "t" x | z
            Trigger: Trigger t1
            """);
        await Assert.That(CatalogText.Dependents(await catalog.DependentsAsync(new(CatalogKind.Column, "code") { Owner = Customers }, CancellationToken.None))).IsEqualTo("""
            Key: Key customers.code_key | Unique: code
            Check: Check customers.odd | code <> '' AND price < 1000
            Index: Index customers.ix | price, lower(code) where price > 5
            View: View v
            """);
        await Assert.That(CatalogText.Dependents(await catalog.DependentsAsync(new(CatalogKind.Column, "price") { Owner = Customers }, CancellationToken.None))).IsEqualTo("""
            Check: Check customers.price > 0 | Check
            Check: Check customers.odd | code <> '' AND price < 1000
            Index: Index customers.ix | price, lower(code) where price > 5
            Computed: Column customers.total
            """);
    }

    /// <summary>A session browses and describes a file through the same catalog.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ServesSession()
    {
        using var directory = new TemporaryDirectory();
        await using var session = await OpenAsync(ProviderText.Sqlite(directory.File(FileName), true), Setup);
        await Assert.That((await SessionReader.ItemsAsync(session, null)).Keys).Contains(Customers);
        await Assert.That((await session.DescribeAsync(new(CatalogKind.Table, "orders"), CancellationToken.None)).RowKey.Count).IsEqualTo("ab".Length);
    }

    /// <summary>Lists, definitions and searches run a constant number of queries.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReadsManyTablesAtOnce()
    {
        var script = new System.Text.StringBuilder("BEGIN;");
        for (var number = 0; number < ManyTables; number++)
        {
            _ = script.Append(System.Globalization.CultureInfo.InvariantCulture, $"CREATE TABLE t{number} (id INTEGER PRIMARY KEY, parent INT REFERENCES t{number}(id), name TEXT UNIQUE);");
        }

        using var directory = new TemporaryDirectory();
        var text = ProviderText.Sqlite(directory.File(FileName), true);
        await using var session = await OpenAsync(text, script.Append("COMMIT;").ToString());
        var query = new CountingQuery(CatalogRecord.From(ProviderDialect.Sqlite.Connect(text)));
        var catalog = SqliteCatalog.Create(query.RunAsync);
        var progress = new ProgressList();
        await Assert.That((await catalog.DatabaseModelAsync(null, progress, CancellationToken.None)).Count).IsEqualTo(ManyTables);
        await Assert.That(progress.Reports[^1]).IsGreaterThanOrEqualTo(ManyTables);
        await Assert.That((await CatalogText.ChildrenAsync(catalog, null)).Length).IsEqualTo(ManyTables);
        await Assert.That((await catalog.SearchAsync("name", SearchLimit, CancellationToken.None)).Count).IsEqualTo(SearchLimit);
        const int constant = 10;
        await Assert.That(query.Count).IsLessThanOrEqualTo(constant);
    }

    /// <summary>Creates a database file.</summary>
    /// <param name="text">Connection string.</param>
    /// <param name="script">Statements that fill it.</param>
    /// <returns>The session.</returns>
    private static async Task<ProviderSession> OpenAsync(string text, string script)
    {
        var session = new ProviderSession(ProviderDialect.Sqlite, text, "sample", "sample");
        _ = await session.ExecuteAsync(script, CancellationToken.None);
        return session;
    }

    /// <summary>Opens a connection with a temporary table and an attached database.</summary>
    /// <param name="text">Connection string.</param>
    /// <returns>The open connection.</returns>
    private static SqliteConnection Extend(string text)
    {
        // A pooled connection would still have the objects of its previous use.
        var connection = new SqliteConnection($"{text};Pooling=False");
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "CREATE TEMP TABLE scratch (id INTEGER); ATTACH ':memory:' AS extra; CREATE TABLE extra.far (id INTEGER PRIMARY KEY);";
        _ = command.ExecuteNonQuery();
        return connection;
    }
}
