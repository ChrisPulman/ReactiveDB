// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.Data.Transfer;
using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Tests.Data.Transfer;

/// <summary>Checks copies of tables between sources.</summary>
public sealed class CopyTests
{
    /// <summary>Referenced table.</summary>
    private const string Customers = "customers";

    /// <summary>Table with a reference, an index and a reserved word as a column.</summary>
    private const string Orders = "orders";

    /// <summary>View that is copied as a table.</summary>
    private const string Big = "big";

    /// <summary>Number of copied tables.</summary>
    private const int Tables = 3;

    /// <summary>Rows of the three tables.</summary>
    private const int Rows = 5;

    /// <summary>Tables with every common type, a reference, keys, an index and a check.</summary>
    private const string Shop = """
        CREATE TABLE customers (id INTEGER PRIMARY KEY, name VARCHAR NOT NULL, code VARCHAR UNIQUE, joined DATE, seen TIMESTAMP,
            balance DECIMAL(12,2) DEFAULT 0, rate DOUBLE, active BOOLEAN, picture BLOB, mark UUID, CHECK (balance >= 0));
        CREATE TABLE orders (id BIGINT PRIMARY KEY, customer INTEGER REFERENCES customers(id), order INTEGER, note VARCHAR);
        CREATE INDEX orders_customer ON orders (customer);
        INSERT INTO customers VALUES
            (1, 'Anna', 'A', DATE '2026-01-31', TIMESTAMP '2026-01-31 14:30:15.123', 12.50, 0.1, true, '\x00FF'::BLOB, '6f9619ff-8b86-d011-b42d-00c04fc964ff'),
            (2, 'O''Neil ü', NULL, NULL, NULL, 0, NULL, false, NULL, NULL);
        INSERT INTO orders VALUES (1, 2, 5, NULL), (9000000000, 1, NULL, 'line' || chr(10) || 'break');
        CREATE VIEW big AS SELECT id, name FROM customers WHERE balance > 1;
        """;

    /// <summary>Copies a database to another adapter and back without changing a value.</summary>
    /// <param name="adapter">Adapter between two ReactiveDB databases.</param>
    /// <returns>Completion of the test.</returns>
    [Test]
    [Arguments(Servers.Sqlite)]
    [Arguments(Servers.PostgreSql)]
    [Arguments(Servers.MySql)]
    [Arguments(Servers.SqlServer)]
    public async Task ValuesSurviveBothWays(string adapter)
    {
        if (await Servers.TryOpenAsync(adapter) is not { } scope)
        {
            return;
        }

        await using var closing = scope;
        await using var source = SourceFactory.CreateMemory(1);
        await using var target = SourceFactory.CreateMemory(1);
        _ = await source.ExecuteAsync(Shop, CancellationToken.None);
        var there = await RunAsync(new(source, await ItemsAsync(source, null), scope.Session, scope.Schema, ExistingTables.Stop, true, false));
        await Assert.That(there.Rows).IsEqualTo(Rows);
        await Assert.That(there.Tables).IsEqualTo(Tables);
        var back = await RunAsync(new(scope.Session, await ItemsAsync(scope.Session, scope.Schema), target, null, ExistingTables.Stop, true, false));
        await Assert.That(back.Rows).IsEqualTo(Rows);
        await Assert.That(await TextAsync(target, Customers)).IsEqualTo(await TextAsync(source, Customers));
        await Assert.That(await TextAsync(target, Orders)).IsEqualTo(await TextAsync(source, Orders));
        await Assert.That(await TextAsync(target, Big)).IsEqualTo(await TextAsync(source, Big));
        var orders = await target.DescribeAsync(new(CatalogKind.Table, Orders), CancellationToken.None);
        await Assert.That(string.Join(',', orders.RowKey)).IsEqualTo("id");
        await Assert.That(orders.ForeignKeys[0].Target.Name).IsEqualTo(Customers);
        await Assert.That(TableCopy.Keyed(orders)).Contains("customer");
        var customers = await target.DescribeAsync(new(CatalogKind.Table, Customers), CancellationToken.None);
        await Assert.That(customers.Column("name")!.Required).IsTrue();
        await Assert.That(TableCopy.Keyed(customers)).Contains("code");
    }

    /// <summary>Keeps types, defaults and checks between two ReactiveDB databases.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    public async Task SameAdapterKeepsTheDefinition()
    {
        await using var source = SourceFactory.CreateMemory(1);
        await using var target = SourceFactory.CreateMemory(1);
        _ = await source.ExecuteAsync(Shop, CancellationToken.None);
        var result = await RunAsync(new(source, await ItemsAsync(source, null), target, null, ExistingTables.Stop, true, false));
        await Assert.That(result.Notes).IsEmpty();
        foreach (var name in (string[])[Customers, Orders])
        {
            var item = new CatalogItem(CatalogKind.Table, name);
            var before = await source.DescribeAsync(item, CancellationToken.None);
            var after = await target.DescribeAsync(item, CancellationToken.None);
            await Assert.That(after.Columns).IsEquivalentTo(before.Columns);
            await Assert.That(after.Checks.Count).IsEqualTo(before.Checks.Count);
            await Assert.That(after.Indexes.Count).IsEqualTo(before.Indexes.Count);
        }
    }

    /// <summary>Stops, keeps, adds or replaces when a table exists, and removes created tables after a failure.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    public async Task ExistingTablesAreTreatedAsChosen()
    {
        await using var source = SourceFactory.CreateMemory(1);
        await using var target = SourceFactory.CreateMemory(1);
        _ = await source.ExecuteAsync("CREATE TABLE a (x INTEGER); INSERT INTO a VALUES (1), (2); CREATE TABLE b (x VARCHAR); INSERT INTO b VALUES ('no number')", CancellationToken.None);
        _ = await target.ExecuteAsync("CREATE TABLE b (x INTEGER); INSERT INTO b VALUES (7)", CancellationToken.None);
        var plan = new CopyPlan(source, await ItemsAsync(source, null), target, null, ExistingTables.Stop, true, false);
        await Assert.That(() => RunAsync(plan)).Throws<InputException>().WithMessageMatching("'b' already exists*");
        await Assert.That(() => RunAsync(plan with { Existing = ExistingTables.Add })).Throws<InputException>();
        await Assert.That((await ItemsAsync(target, null)).Length).IsEqualTo(1);
        var skipped = await RunAsync(plan with { Existing = ExistingTables.Skip });
        await Assert.That(skipped.Notes.Count).IsEqualTo(1);
        await Assert.That(await SessionReader.TextAsync(target, "SELECT x FROM b")).IsEqualTo("7");
        var replaced = await RunAsync(plan with { Existing = ExistingTables.Replace, SkipsErrors = true });
        await Assert.That(replaced.Rejected).IsEqualTo(1);
        await Assert.That(await SessionReader.TextAsync(target, "SELECT count(*) FROM a")).IsEqualTo("2");
        await Assert.That(await SessionReader.TextAsync(target, "SELECT count(*) FROM b")).IsEqualTo("0");
    }

    /// <summary>Tables that refer to each other receive the rows of the source, and keep theirs when another table still needs one of them.</summary>
    /// <param name="adapter">Adapter of the destination.</param>
    /// <returns>Completion of the test.</returns>
    [Test]
    [Arguments(null)]
    [Arguments(Servers.Sqlite)]
    [Arguments(Servers.PostgreSql)]
    [Arguments(Servers.MySql)]
    [Arguments(Servers.SqlServer)]
    public async Task RelatedTablesAreReplaced(string? adapter)
    {
        await using var memory = SourceFactory.CreateMemory(1);
        await using var scope = adapter is null ? null : await Servers.TryOpenAsync(adapter);
        if (adapter is not null && scope is null)
        {
            return;
        }

        await using var source = SourceFactory.CreateMemory(1);
        _ = await source.ExecuteAsync(Shop, CancellationToken.None);
        IDataSession target = scope is null ? memory : scope.Session;
        var schema = scope?.Schema;
        var items = await ItemsAsync(source, null);
        _ = await RunAsync(new(source, items, target, schema, ExistingTables.Stop, true, false));
        _ = await source.ExecuteAsync("DELETE FROM orders WHERE id = 1; UPDATE customers SET name = 'Berta' WHERE id = 1", CancellationToken.None);
        var plan = new CopyPlan(source, items, target, schema, ExistingTables.Replace, true, false);
        var replaced = await RunAsync(plan);
        await Assert.That(replaced.Tables).IsEqualTo(Tables);
        await Assert.That(replaced.Rows).IsEqualTo(Rows - 1);

        // The table without a key is not emptied together with the others, because the removal could not be undone with it.
        var undoable = Array.FindAll([.. memory.Undo.Entries.Value], static entry => entry is { Tables.Count: Tables - 1, Refusal: null });
        await Assert.That(undoable.Length).IsEqualTo(adapter is null ? 1 : 0);
        var there = Array.Find(await ItemsAsync(target, schema), static item => item.Name == Customers)!;
        var customers = target.Dialect.Relation(there);
        await Assert.That(await SessionReader.TextAsync(target, $"SELECT name FROM {customers} ORDER BY id")).IsEqualTo("Berta;O'Neil ü");

        var visits = target.Dialect.Relation(there with { Name = "visits" });
        _ = await target.ExecuteAsync($"CREATE TABLE {visits} (id INTEGER PRIMARY KEY, customer INTEGER, FOREIGN KEY (customer) REFERENCES {customers}(id))", CancellationToken.None);
        _ = await target.ExecuteAsync($"INSERT INTO {visits} VALUES (1, 1)", CancellationToken.None);
        await Assert.That(() => RunAsync(plan)).Throws<Exception>();
        await Assert.That(await SessionReader.TextAsync(target, $"SELECT count(*) FROM {target.Dialect.Relation(there with { Name = Orders })}")).IsEqualTo("1");
        await Assert.That(() => RunAsync(plan with { Source = target, Items = [there] })).Throws<InputException>().WithMessageMatching("*onto itself*");
    }

    /// <summary>Copies tables.</summary>
    /// <param name="plan">What is copied.</param>
    /// <returns>Outcome.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static Task<CopyResult> RunAsync(CopyPlan plan) => CopyRun.RunAsync(plan, new Progress<WorkProgress>(), CancellationToken.None);

    /// <summary>Reads the rows of a table.</summary>
    /// <param name="session">Source.</param>
    /// <param name="table">Table.</param>
    /// <returns>Rows in the order of the key.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static Task<string> TextAsync(IDataSession session, string table) => SessionReader.TextAsync(session, $"SELECT * FROM {table} ORDER BY id");

    /// <summary>Lists the tables and views of a schema.</summary>
    /// <param name="session">Source.</param>
    /// <param name="schema">Schema, or null.</param>
    /// <returns>Entries.</returns>
    private static async Task<CatalogItem[]> ItemsAsync(IDataSession session, string? schema)
    {
        var items = new List<CatalogItem>();
        await foreach (var item in RelationList.ReadAsync(session, null, CancellationToken.None))
        {
            if (RelationList.IsIn(session, item, schema))
            {
                items.Add(item);
            }
        }

        return [.. items];
    }
}
