// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Hub;
using ReactiveDB.UI.Data.Native;
using ReactiveDB.UI.Tests.Features.Sources;

namespace ReactiveDB.UI.Tests.Data.Hub;

/// <summary>Tests that every form of a statement returns the same rows from several sources as from one database.</summary>
public sealed class HubStatementTests
{
    /// <summary>Table of the relational database.</summary>
    private const string Orders = "orders";

    /// <summary>Name of the combined source.</summary>
    private const string Combined = "combined";

    /// <summary>A star returns all columns, whatever stands before and after it.</summary>
    /// <param name="adapter">Relational source.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodDataSource(typeof(Servers), nameof(Servers.All))]
    public async Task StarsReturnEveryColumn(string adapter)
    {
        await using var sources = await HubSources.CreateAsync(adapter);
        await using var hub = await sources.CombineAsync();
        var expected = await SessionReader.TextAsync(hub, "SELECT id, customer_id, amount, placed, note, paid FROM orders ORDER BY id");
        foreach (var start in (string[])["SELECT * FROM orders", "SELECT * FROM main.orders AS o", "SELECT o.* FROM orders o", "FROM orders", "TABLE orders"])
        {
            var sql = $"{start} ORDER BY id";
            await Assert.That(await SessionReader.TextAsync(hub, sql)).IsEqualTo(expected);
        }

        await Assert.That(await SessionReader.TextAsync(hub, "SELECT * FROM regions r JOIN customers c ON c.region = r.code WHERE c.id = 2")).IsEqualTo("s|South|2|Bob|s");
        await Assert.That(await SessionReader.TextAsync(hub, "SELECT * FROM customers AS t(a, b, c) WHERE a = 1")).IsEqualTo("1|Ann|n");
    }

    /// <summary>A common table expression hides a combined table of the same name where it can be used, and reads the table itself.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DefinitionsHideTables()
    {
        await using var sources = await HubSources.CreateAsync(Servers.Sqlite);
        await using var hub = await sources.CombineAsync();
        await Assert.That(await SessionReader.TextAsync(hub, "WITH orders AS (SELECT id FROM orders WHERE id > 1) SELECT * FROM orders ORDER BY id")).IsEqualTo("2;3");
        await Assert.That(await SessionReader.TextAsync(hub, "WITH a AS (SELECT id FROM orders), orders AS (SELECT 7 AS id) SELECT (SELECT count(*) FROM a), id FROM orders")).IsEqualTo("3|7");
        await Assert.That(await SessionReader.TextAsync(hub, "SELECT count(*) FROM (WITH orders AS (SELECT 1 AS id) SELECT id FROM orders) AS q, orders")).IsEqualTo("3");
        await Assert.That(await SessionReader.TextAsync(hub, "WITH RECURSIVE orders(id) AS (SELECT 1 UNION ALL SELECT id + 1 FROM orders WHERE id < 5) SELECT count(*) FROM orders")).IsEqualTo("5");
    }

    /// <summary>Servers check dates and ranges, so that the other rows are not read.</summary>
    /// <param name="adapter">Relational source.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodDataSource(typeof(Servers), nameof(Servers.All))]
    public async Task SourcesCheckDatesAndRanges(string adapter)
    {
        const long matches = 2;
        await using var sources = await HubSources.CreateAsync(adapter);
        await using var hub = await sources.CombineAsync();
        var orders = HubSources.Table(hub, Orders);
        await Assert.That(await SessionReader.TextAsync(hub, "SELECT id FROM orders WHERE id BETWEEN 2 AND 3 AND note IS NOT NULL")).IsEqualTo("3");
        await Assert.That(orders.LatestRows).IsEqualTo(matches);
        var before = orders.TotalRows;
        await Assert.That(await SessionReader.TextAsync(hub, "SELECT count(*) FROM orders WHERE placed >= TIMESTAMP '2026-01-04 00:00:00'")).IsEqualTo("1");
        await Assert.That(await SessionReader.TextAsync(hub, "SELECT count(*) FROM orders WHERE placed BETWEEN DATE '2026-01-03' AND TIMESTAMP '2026-01-03 12:00:00'")).IsEqualTo("1");

        // SQLite has no dates. Its text can be written in many ways, which only the engine compares correctly.
        await Assert.That(orders.TotalRows - before).IsEqualTo(adapter is Servers.Sqlite ? HubSources.OrderRows * matches : matches);
    }

    /// <summary>Conditions are not moved to the source when the other rows decide about the result.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EveryRowCountsForPositions()
    {
        await using var sources = await HubSources.CreateAsync(Servers.Sqlite);
        await using var hub = await sources.CombineAsync();
        await Assert.That(await SessionReader.TextAsync(hub, "SELECT o.id, c.name FROM orders o POSITIONAL JOIN customers c WHERE o.id >= 2")).IsEqualTo("2|Bob;3|NULL");
        await Assert.That(await SessionReader.TextAsync(hub, "SELECT a.id, b.id FROM orders a ASOF JOIN orders b ON a.customer_id = b.customer_id AND a.id >= b.id WHERE b.id = 1")).IsEqualTo("1|1");
    }

    /// <summary>The statements that list tables include those of other sources.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ListsTables()
    {
        await using var sources = await HubSources.CreateAsync(Servers.Sqlite);
        await using var hub = await sources.CombineAsync();
        _ = await SessionReader.TextAsync(hub, "CREATE TABLE mine(id INTEGER)");
        await Assert.That(await SessionReader.TextAsync(hub, "SHOW TABLES")).IsEqualTo("customers;mine;orders;regions");
        await Assert.That(await SessionReader.TextAsync(hub, "show all tables")).IsEqualTo($"customers|customers.csv;mine|{Combined};orders|{sources.Relational.Name};regions|base.dbrx");
        await using var empty = new HubSession("empty");
        await Assert.That(await SessionReader.TextAsync(empty, "SHOW TABLES")).IsEqualTo(string.Empty);
    }

    /// <summary>An empty file has no columns and cannot be queried, which is said when it is selected. The former selection stays.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RefusesTablesWithoutColumns()
    {
        using var directory = new TemporaryDirectory();
        var path = directory.File("empty.csv");
        await File.WriteAllTextAsync(path, string.Empty);
        await using var file = await SourceFactory.OpenPathAsync(path, CancellationToken.None);
        var items = await SessionReader.ItemsAsync(file, null);
        await using var hub = new HubSession(Combined);
        var error = await Assert.That(async () => await hub.SelectAsync([new(file, items[file.Name], "empty")], CancellationToken.None)).Throws<InvalidOperationException>();
        await Assert.That(error!.Message).Contains("from empty.csv has no columns");
        await Assert.That(hub.Tables).IsEmpty();
    }

    /// <summary>Only the tables of the latest query have rows that it read.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CountsRowsOfTheLatestQuery()
    {
        await using var sources = await HubSources.CreateAsync(Servers.Sqlite);
        await using var hub = await sources.CombineAsync();
        _ = await SessionReader.TextAsync(hub, "SELECT count(*) FROM orders");
        _ = await SessionReader.TextAsync(hub, "SELECT count(*) FROM customers");
        await Assert.That(HubSources.Table(hub, Orders).LatestRows).IsEqualTo(0);
        await Assert.That(HubSources.Table(hub, Orders).TotalRows).IsEqualTo(HubSources.OrderRows);
    }

    /// <summary>A date without a month or a day is missing, and a time can be longer than a day, instead of making the table unreadable.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReadsDatesThatOnlyMySqlHas()
    {
        await using var scope = await Servers.TryOpenAsync(Servers.MySql);
        if (scope is null)
        {
            return;
        }

        _ = await SessionReader.TextAsync(scope.Session, "CREATE TABLE odd(id INT PRIMARY KEY, day DATE, moment DATETIME, length TIME)");
        _ = await SessionReader.TextAsync(scope.Session, "INSERT IGNORE INTO odd VALUES (1, '0000-00-00', '0000-00-00 00:00:00', '-100:10:00'), (2, '2026-01-02', '2026-01-02 03:04:05', '10:11:12')");
        await using var hub = new HubSession(Combined);
        await hub.SelectAsync([new(scope.Session, new(CatalogKind.Table, "odd", scope.Schema), "odd")], CancellationToken.None);
        await Assert.That(await SessionReader.TextAsync(hub, "SELECT * FROM odd ORDER BY id")).IsEqualTo("1|NULL|NULL|-100:10:00;2|2026-01-02|2026-01-02 03:04:05|10:11:12");
    }

    /// <summary>Tables of a .NET application, of an attached database and of another schema are combined like other tables.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CombinesEveryNativeTable()
    {
        using var directory = new TemporaryDirectory();
        await DatabaseSamples.CreateApplicationAsync(directory.File("application.dbrx"));
        var options = new NativeOpenOptions { AskKey = static (_, _) => Task.FromResult<string?>("Id") };
        await using var application = await SourceFactory.OpenDatabaseAsync(directory.File("application.dbrx"), options, CancellationToken.None);
        await using var other = SourceFactory.CreateMemory(1);
        _ = await SessionReader.TextAsync(other, "CREATE SCHEMA sales; CREATE TABLE sales.orders(id INTEGER, note VARCHAR); INSERT INTO sales.orders VALUES (2, 'late')");
        _ = await other.Attachments.AttachAsync("stock", ":memory:", false, CancellationToken.None);
        _ = await SessionReader.TextAsync(other, "CREATE TABLE stock.main.orders(id INTEGER, place VARCHAR); INSERT INTO stock.main.orders VALUES (2, 'shelf')");
        await using var hub = new HubSession(Combined);
        await hub.SelectAsync(
            [
                new(application, new(CatalogKind.Table, DatabaseSamples.Orders, "main"), Orders),
                new(other, new(CatalogKind.Table, Orders, "sales"), "notes"),
                new(other, new(CatalogKind.Table, Orders, "main", null, "stock"), "places"),
            ],
            CancellationToken.None);
        await Assert.That(await SessionReader.TextAsync(hub, "SELECT o.region, n.note, p.place FROM orders o JOIN notes n ON n.id = o.id JOIN places p ON p.id = n.id")).IsEqualTo("West|late|shelf");
        await Assert.That(await SessionReader.TextAsync(hub, "SELECT * FROM notes")).IsEqualTo("2|late");
        await Assert.That(async () => await SessionReader.TextAsync(hub, "DELETE FROM notes")).Throws<InvalidOperationException>();
    }

    /// <summary>A copy in memory stays when its source closes. The other tables of the source leave.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CopiesOutliveTheirSource()
    {
        await using var sources = await HubSources.CreateAsync(Servers.Sqlite);
        await using var hub = await sources.CombineAsync();
        _ = await hub.LoadAsync(HubSources.Table(hub, Orders), new Progress<long>(), CancellationToken.None);
        var removed = await hub.ReleaseAsync(static table => table.Name is not "customers");
        await Assert.That(removed.Count).IsEqualTo(1 + 1);
        await Assert.That(hub.Tables.Count).IsEqualTo(1);
        await Assert.That(hub.Engine.Attachments.Items).IsEmpty();
        await Assert.That(hub.OwnTables).IsNotEmpty();
        await Assert.That(await SessionReader.TextAsync(hub, "SELECT count(*) FROM orders")).IsEqualTo("3");
    }

    /// <summary>A table of the combined source is not taken for the copy of a selected table with the same name.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task OwnTablesKeepTheirNames()
    {
        await using var sources = await HubSources.CreateAsync(Servers.Sqlite);
        await using var hub = await sources.CombineAsync("customers");
        _ = await SessionReader.TextAsync(hub, "CREATE TABLE Orders(id INTEGER)");
        await Assert.That(string.Join(',', hub.OwnTables)).IsEqualTo("Orders");
        await Assert.That(async () => await hub.SelectAsync([sources.Choice(Orders, Orders)], CancellationToken.None)).Throws<InvalidOperationException>();
        await Assert.That(hub.Tables.Count).IsEqualTo(1);
        await hub.SelectAsync([sources.Choice(Orders, "sold")], CancellationToken.None);
        await Assert.That(await SessionReader.TextAsync(hub, "SELECT (SELECT count(*) FROM sold), (SELECT count(*) FROM Orders)")).IsEqualTo("3|0");
    }
}
