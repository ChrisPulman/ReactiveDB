// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Native;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Tests.Data.Schema;

/// <summary>Checks the catalog of ReactiveDB databases.</summary>
public sealed class NativeCatalogTests
{
    /// <summary>Second schema of the script.</summary>
    private const string App = "app";

    /// <summary>Table whose name exists in two schemas.</summary>
    private const string Customers = "customers";

    /// <summary>Table with a composite key.</summary>
    private const string Orders = "orders";

    /// <summary>Name given to the attached database.</summary>
    private const string Attached = "extra";

    /// <summary>Tables created to check that the number of queries is constant.</summary>
    private const int ManyTables = 300;

    /// <summary>Results requested from a search.</summary>
    private const int SearchLimit = 20;

    /// <summary>Character that the engine stores between a schema and a name.</summary>
    private const char StoredSeparator = '\u2040';

    /// <summary>Script with composite keys, references between schemas, indexes, views, a sequence and functions.</summary>
    private const string Setup = """
        CREATE SCHEMA app;
        CREATE SEQUENCE numbers START WITH 5 INCREMENT BY 2;
        CREATE TABLE app.customers (id INTEGER PRIMARY KEY, code VARCHAR(20) NOT NULL DEFAULT 'it''s, (x)', price DECIMAL(10,2) CHECK (price > 0),
          n BIGINT DEFAULT nextval('numbers'), CONSTRAINT code_key UNIQUE (code), CHECK (code <> '' AND price < 1000));
        CREATE TABLE app.orders (customer_id INTEGER, line SMALLINT, note VARCHAR, PRIMARY KEY (customer_id, line), FOREIGN KEY (customer_id) REFERENCES app.customers (id));
        CREATE TABLE customers (id INTEGER, boss INTEGER, a INTEGER, PRIMARY KEY (id), FOREIGN KEY (boss) REFERENCES customers (id), FOREIGN KEY (a) REFERENCES app.customers (id));
        CREATE INDEX ix ON app.customers (price, code);
        CREATE UNIQUE INDEX ux ON app.orders (note);
        CREATE VIEW app.v AS SELECT id, code || 'x' AS c FROM app.customers;
        CREATE VIEW labelled (a, b) AS SELECT id, boss FROM customers;
        CREATE MACRO twice(x) AS x * 2;
        CREATE MACRO plus(a) AS a, (a, b) AS a + b;
        CREATE MACRO app.big(low) AS TABLE SELECT * FROM app.customers WHERE id > low;
        INSERT INTO app.customers (id, code, price) VALUES (1, 'a', 5), (2, 'b', 6);
        """;

    /// <summary>The explorer lists schemas, tables, views, folders and column badges.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ListsEverything()
    {
        await using var session = await OpenAsync(Setup);
        await Assert.That(await CatalogText.TreeAsync(session.Catalog, null)).IsEqualTo("""
            Schema main
              Table customers rows 0
                Column id | INTEGER [Required, PrimaryKey]
                Column boss | INTEGER [ForeignKey]
                Column a | INTEGER [ForeignKey]
                Folder Keys and checks | 1
                  Key Primary key | id
                Folder Foreign keys | 2
                  ForeignKey boss → customers (id)
                  ForeignKey a → app.customers (id)
              View labelled
                Column a | INTEGER
                Column b | INTEGER
              Folder Sequences | 1
                Sequence numbers
              Folder Functions | 3
                Routine plus | (a)
                Routine plus | (a, b)
                Routine twice | (x)
            Schema app
              Table customers rows 2
                Column id | INTEGER [Required, PrimaryKey]
                Column code | VARCHAR(20) [Required, Unique]
                Column price | DECIMAL(10,2)
                Column n | BIGINT
                Folder Keys and checks | 4
                  Key Primary key | id
                  Key code_key | Unique: code
                  Check price > 0 | Check
                  Check code <> '' AND price < 1000 | Check
                Folder Indexes | 1
                  Index ix | price, code
              Table orders rows 0
                Column customer_id | INTEGER [Required, PrimaryKey, ForeignKey]
                Column line | SMALLINT [Required, PrimaryKey]
                Column note | VARCHAR
                Folder Keys and checks | 1
                  Key Primary key | customer_id, line
                Folder Foreign keys | 1
                  ForeignKey customer_id → customers (id)
                Folder Indexes | 1
                  Index ux | Unique: note
              View v
                Column id | INTEGER
                Column c | VARCHAR
              Folder Functions | 1
                Routine big | (low) returns rows
            """);
    }

    /// <summary>One table and the whole database have the same complete definitions, in which the stored separator never appears.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DescribesTables()
    {
        await using var session = await OpenAsync(Setup);
        var tables = await session.Catalog.DatabaseModelAsync(null, null, CancellationToken.None);
        await Assert.That(CatalogText.Describe(tables)).IsEqualTo("""
            Table app.customers rows 2!
              id: INTEGER required
              code: VARCHAR(20) required default 'it''s, (x)'
              price: DECIMAL(10,2)
              n: BIGINT default nextval('numbers')
              primary key (id)
              unique code_key(code)
              check (price > 0)
              check (code <> '' AND price < 1000)
              index ix(price + code)
            Table app.orders rows 0!
              customer_id: INTEGER required
              line: SMALLINT required
              note: VARCHAR
              primary key (customer_id, line)
              foreign key (customer_id) to app.customers(id)
              unique index ux(note)
            View app.v
              id: INTEGER
              c: VARCHAR
            Table main.customers rows 0!
              id: INTEGER required
              boss: INTEGER
              a: INTEGER
              primary key (id)
              foreign key (boss) to main.customers(id)
              foreign key (a) to app.customers(id)
            View main.labelled
              a: INTEGER
              b: INTEGER
            """);
        foreach (var table in tables)
        {
            var one = await session.DescribeAsync(table.Item, CancellationToken.None);
            await Assert.That(CatalogText.Describe(one)).IsEqualTo(CatalogText.Describe(table));
            await Assert.That(one.Definition).IsEqualTo(table.Definition);
            await Assert.That(one.ToString()).DoesNotContain(StoredSeparator);
            await Assert.That(one.ReadOnlyReason is null).IsEqualTo(one.Item.Kind is CatalogKind.Table);
        }
    }

    /// <summary>Generated definitions create the same database again.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DefinitionsRunAgain()
    {
        await using var session = await OpenAsync(Setup);
        await using var copy = await OpenAsync("CREATE SCHEMA app; CREATE SEQUENCE numbers START WITH 5 INCREMENT BY 2;");
        var tables = await session.Catalog.DatabaseModelAsync(null, null, CancellationToken.None);
        foreach (var table in tables)
        {
            _ = await copy.ExecuteAsync(table.Definition!, CancellationToken.None);
        }

        foreach (var program in (string[])["plus", "twice"])
        {
            _ = await copy.ExecuteAsync((await session.Catalog.RoutineAsync(new(CatalogKind.Routine, program, "main"), CancellationToken.None)).Definition!, CancellationToken.None);
        }

        var copies = await copy.Catalog.DatabaseModelAsync(null, null, CancellationToken.None);
        await Assert.That(CatalogText.Describe(copies)).IsEqualTo(CatalogText.Describe(tables).Replace("rows 2", "rows 0", StringComparison.Ordinal));
        await Assert.That(await SessionReader.TextAsync(copy, "SELECT plus(1) AS a, plus(1, 2) AS b, twice(4) AS c")).IsEqualTo("1|3|8");
    }

    /// <summary>A search finds tables before columns, and a dot selects the schema or table.</summary>
    /// <param name="text">Typed text.</param>
    /// <param name="expected">Expected entries.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("CUST", "Table app.customers\nTable main.customers\nColumn app.orders.customer_id | INTEGER")]
    [Arguments("app.cust", "Table app.customers")]
    [Arguments("customers.co", "Column app.customers.code | VARCHAR(20)")]
    [Arguments("app.customers.co", "Column app.customers.code | VARCHAR(20)")]
    [Arguments("it's", "")]
    [Arguments(" ", "")]
    public async Task Searches(string text, string expected)
    {
        await using var session = await OpenAsync(Setup);
        await Assert.That(CatalogText.Items(await session.Catalog.SearchAsync(text, SearchLimit, CancellationToken.None))).IsEqualTo(expected);
    }

    /// <summary>Views, foreign keys, defaults, functions and parts of the same table are found before a change.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FindsDependents()
    {
        await using var session = await OpenAsync(Setup);
        await Assert.That(await DependentsAsync(session, new(CatalogKind.Table, Customers, App))).IsEqualTo("""
            ForeignKey: Table app.orders | customer_id
            ForeignKey: Table main.customers | a
            View: View app.v
            Routine: Routine app.big
            """);
        await Assert.That(await DependentsAsync(session, new(CatalogKind.Table, Customers, "main"))).IsEqualTo("View: View main.labelled");
        await Assert.That(await DependentsAsync(session, new(CatalogKind.Sequence, "numbers", "main"))).IsEqualTo("Default: Column app.customers.n | nextval('numbers')");
        await Assert.That(await DependentsAsync(session, new(CatalogKind.Column, "code", App) { Owner = Customers })).IsEqualTo("""
            Key: Key app.customers.code_key | Unique: code
            Check: Check app.customers.code <> '' AND price < 1000 | Check
            Index: Index app.customers.ix | price, code
            View: View app.v
            Routine: Routine app.big
            """);
    }

    /// <summary>Sequences and functions have details and statements that create them again.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DescribesPrograms()
    {
        await using var session = await OpenAsync(Setup);
        var sequence = await session.Catalog.SequenceAsync(new(CatalogKind.Sequence, "numbers", "main"), CancellationToken.None);
        await Assert.That($"{sequence.Start} {sequence.Increment} {sequence.Minimum} {sequence.Current}").IsEqualTo("5 2 1 7");
        await Assert.That(sequence.Definition).StartsWith("CREATE SEQUENCE numbers START WITH 5 INCREMENT BY 2");
        var forms = await session.Catalog.RoutineAsync(new(CatalogKind.Routine, "plus", "main") { Arguments = "a, b" }, CancellationToken.None);
        await Assert.That(forms.Parameters.Count).IsEqualTo("ab".Length);
        await Assert.That(forms.Parameters[1].Name).IsEqualTo("b");
        await Assert.That(forms.Definition).IsEqualTo("CREATE MACRO plus(a) AS a, (a, b) AS a + b;");
        await Assert.That(forms.Note).StartsWith("This function has 2 forms");
        var rows = await session.Catalog.RoutineAsync(new(CatalogKind.Routine, "big", App), CancellationToken.None);
        await Assert.That(rows.Definition).IsEqualTo("CREATE MACRO app.big(low) AS TABLE SELECT * FROM app.customers WHERE id > low;");
        await Assert.That(rows.Returns).IsEqualTo("rows");
        await Assert.That(async () => await session.Catalog.RoutineAsync(new(CatalogKind.Routine, "missing", App), CancellationToken.None)).Throws<InvalidOperationException>();
    }

    /// <summary>Temporary objects of the database's direct session appear in its catalog, and broken views explain themselves.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ListsTemporaryAndBrokenEntries()
    {
        await using var session = await OpenAsync("CREATE TABLE gone (x INTEGER); CREATE VIEW broken AS SELECT x FROM gone;");
        _ = await session.Store.Executor.ExecuteSqlAsync("CREATE TEMP TABLE scratch (id INTEGER)", CancellationToken.None);
        _ = await session.Store.WriteAsync(
            static (transaction, _) =>
            {
                transaction.Drop("gone");
                return ValueTask.CompletedTask;
            },
            CancellationToken.None);
        await Assert.That(await CatalogText.TreeAsync(session.Catalog, null)).IsEqualTo("""
            Schema main
              View broken
                Column x
            Schema temp
              Table scratch rows 0
                Column id | INTEGER
            """);
        var broken = await session.DescribeAsync(new(CatalogKind.View, "broken", "main"), CancellationToken.None);
        await Assert.That(broken.ReadOnlyReason).StartsWith("This view cannot be read.");
        await Assert.That(async () => await session.DescribeAsync(new(CatalogKind.Table, "gone", "main"), CancellationToken.None)).Throws<InvalidOperationException>();
    }

    /// <summary>Tables that an application created without SQL are listed and explained.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RecognizesApplicationTables()
    {
        var database = new Database();
        var definition = new TableDefinition<int, (int Id, string Name)>("readings", static row => row.Id)
            .WithKeyColumn("id", static row => row.Id)
            .WithColumn("name", static row => row.Name);
        _ = await database.WriteAsync(
            async (transaction, token) => _ = await transaction.Create(definition).InsertAsync([(1, "one")], token),
            CancellationToken.None);
        var catalog = NativeCatalog.Create(() => [CatalogDatabase.From(null, false, database.Current)]);
        var table = (await catalog.DatabaseModelAsync(null, null, CancellationToken.None))[0];
        await Assert.That(CatalogText.Describe(table)).StartsWith("Table main.readings is APPLICATION TABLE rows 1!\n  id: ");
        await Assert.That(table.ReadOnlyReason).StartsWith("A .NET application created this table.");
        await Assert.That(table.Definition).IsNull();
    }

    /// <summary>Attached databases have their own schemas and are described completely.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DescribesAttachedDatabases()
    {
        var other = new Database();
        _ = await other.ExecuteBatchAsync($"BEGIN; {Setup} COMMIT;", CancellationToken.None);
        var database = new Database();
        var catalog = NativeCatalog.Create(() => [CatalogDatabase.From(null, false, database.Current), CatalogDatabase.From(Attached, true, other.Current)]);
        var root = await CatalogText.ChildrenAsync(catalog, null);
        await Assert.That(CatalogText.Items(root)).IsEqualTo("Schema main.main\nDatabase extra.extra");
        await Assert.That(root[1].IsReadOnly).IsTrue();
        var schemas = await CatalogText.ChildrenAsync(catalog, root[1]);
        await Assert.That(CatalogText.Items(schemas)).IsEqualTo("Schema extra.main.main\nSchema extra.app.app");
        var tables = await CatalogText.ChildrenAsync(catalog, schemas[1]);
        await Assert.That(Array.TrueForAll(tables, static table => table.IsReadOnly)).IsTrue();
        var orders = await catalog.DescribeAsync(new(CatalogKind.Table, Orders, App, null, Attached), CancellationToken.None);
        await Assert.That(CatalogText.Describe(orders)).IsEqualTo("""
            Table extra.app.orders rows 0!
              customer_id: INTEGER required
              line: SMALLINT required
              note: VARCHAR
              primary key (customer_id, line)
              foreign key (customer_id) to extra.app.customers(id)
              unique index ux(note)
            """);
        var models = await catalog.DatabaseModelAsync(root[1], null, CancellationToken.None);
        await Assert.That(models.Count).IsEqualTo("orders customers v customers labelled".Split(' ').Length);
        await Assert.That(CatalogText.Items(await catalog.SearchAsync("orders.note", SearchLimit, CancellationToken.None))).IsEqualTo("Column extra.app.orders.note | VARCHAR");
        await Assert.That(await catalog.DependentsAsync(new(CatalogKind.Table, Orders, App, null, Attached), CancellationToken.None)).IsNotNull();
    }

    /// <summary>Lists, definitions and searches run a constant number of queries, report progress and can be stopped.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReadsManyTablesAtOnce()
    {
        var database = new Database();
        var script = new System.Text.StringBuilder("BEGIN;");
        for (var number = 0; number < ManyTables; number++)
        {
            _ = script.Append(System.Globalization.CultureInfo.InvariantCulture, $"CREATE TABLE t{number} (id INTEGER PRIMARY KEY, name VARCHAR);");
        }

        _ = await database.ExecuteBatchAsync(script.Append("COMMIT;").ToString(), CancellationToken.None);
        var query = new CountingQuery((sql, _, token) => database.Current.QuerySql(sql, token));
        var catalog = NativeCatalog.Create(() => [new(null, false, query.RunAsync)]);
        var progress = new ProgressList();
        await Assert.That((await catalog.DatabaseModelAsync(null, progress, CancellationToken.None)).Count).IsEqualTo(ManyTables);
        await Assert.That(progress.Reports[^1]).IsGreaterThanOrEqualTo(ManyTables);
        await Assert.That((await CatalogText.ChildrenAsync(catalog, new(CatalogKind.Schema, "main", "main"))).Length).IsEqualTo(ManyTables);
        await Assert.That((await catalog.SearchAsync("t1", SearchLimit, CancellationToken.None)).Count).IsEqualTo(SearchLimit);
        const int constant = 10;
        await Assert.That(query.Count).IsLessThanOrEqualTo(constant);
        using var stopped = new CancellationTokenSource();
        await stopped.CancelAsync();
        await Assert.That(async () => await catalog.DatabaseModelAsync(null, null, stopped.Token)).Throws<OperationCanceledException>();
    }

    /// <summary>Creates an in-memory database.</summary>
    /// <param name="script">Statements that fill it.</param>
    /// <returns>The session.</returns>
    private static async Task<NativeSession> OpenAsync(string script)
    {
        var session = new NativeSession(NativeStore.CreateMemory(null), "memory", "memory");
        _ = await session.ExecuteAsync(script, CancellationToken.None);
        return session;
    }

    /// <summary>Finds dependencies.</summary>
    /// <param name="session">Open session.</param>
    /// <param name="item">Table, sequence or column.</param>
    /// <returns>The dependencies as text.</returns>
    private static async Task<string> DependentsAsync(NativeSession session, CatalogItem item) =>
        CatalogText.Dependents(await session.Catalog.DependentsAsync(item, CancellationToken.None));
}
