// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Hub;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.State.Code.Functions;

namespace ReactiveDB.UI.Tests.Data.Hub;

/// <summary>Tests queries that use tables of several sources.</summary>
public sealed class HubSessionTests
{
    /// <summary>Rows of the large table.</summary>
    private const int LargeRows = 50_000;

    /// <summary>Rows that a query with a limit can read at most, which is the size of the first batches.</summary>
    private const long EarlyRows = 1024;

    /// <summary>Table of the relational database.</summary>
    private const string Orders = "orders";

    /// <summary>Table of the ReactiveDB database.</summary>
    private const string Regions = "regions";

    /// <summary>Decimal column.</summary>
    private const string Amount = "amount";

    /// <summary>Joins a file, a relational database and a ReactiveDB database.</summary>
    private const string Join = """
        SELECT c.name, CAST(sum(o.amount) AS DOUBLE) AS total, r.region
        FROM customers c JOIN orders AS o ON o.customer_id = c.id
        JOIN regions r ON r.code = c.region
        GROUP BY c.name, r.region ORDER BY c.name
        """;

    /// <summary>Uses two sources in a common table expression and a subquery.</summary>
    private const string Nested = """
        WITH a AS (SELECT * FROM orders WHERE amount > 6)
        SELECT count(*) FROM a WHERE EXISTS (SELECT 1 FROM customers WHERE id = a.customer_id)
        """;

    /// <summary>Result of the join.</summary>
    private const string Joined = "Ann|15.5|North;Bob|7|South";

    /// <summary>Counts the orders.</summary>
    private const string CountOrders = "SELECT count(*) FROM orders";

    /// <summary>Tables of all kinds of sources are joined in one statement, and the rows read from each of them are counted.</summary>
    /// <param name="adapter">Relational source.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodDataSource(typeof(Servers), nameof(Servers.All))]
    public async Task JoinsSources(string adapter)
    {
        await using var sources = await HubSources.CreateAsync(adapter);
        await using var hub = await sources.CombineAsync();
        await Assert.That(await SessionReader.TextAsync(hub, Join)).IsEqualTo(Joined);
        await Assert.That(HubSources.Table(hub, Orders).LatestRows).IsEqualTo(HubSources.OrderRows);
        await Assert.That(await SessionReader.TextAsync(hub, Nested)).IsEqualTo("2");
        await Assert.That(await SessionReader.TextAsync(hub, "SELECT id, placed, note, paid FROM orders ORDER BY id")).IsEqualTo(sources.OrderText);
        await Assert.That(await SessionReader.TextAsync(hub, $"{CountOrders}; SELECT max(id) FROM customers")).IsEqualTo("2");
    }

    /// <summary>A limit and a condition on a whole number are applied by the source, so that a large table is not read completely.</summary>
    /// <param name="adapter">Relational source.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodDataSource(typeof(Servers), nameof(Servers.All))]
    public async Task ReadsOnlyWhatIsNeeded(string adapter)
    {
        await using var sources = await HubSources.CreateAsync(adapter);
        await sources.AddLargeAsync(LargeRows);
        await using var hub = await sources.CombineAsync("large");
        var large = HubSources.Table(hub, "large");
        await Assert.That(await SessionReader.TextAsync(hub, "SELECT count(*) FROM (SELECT * FROM large LIMIT 5)")).IsEqualTo("5");
        await Assert.That(large.LatestRows).IsLessThanOrEqualTo(EarlyRows);
        await Assert.That(await SessionReader.TextAsync(hub, "SELECT l.id, l.name FROM large l WHERE l.id = 777")).IsEqualTo("777|row 777");
        await Assert.That(large.LatestRows).IsEqualTo(1);
        await Assert.That(await SessionReader.TextAsync(hub, "SELECT count(*), max(id) FROM large")).IsEqualTo($"{LargeRows}|{LargeRows - 1}");
        await Assert.That(large.LatestRows).IsEqualTo(LargeRows);
    }

    /// <summary>The selection changes without losing open editors and tables of the user.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SelectionChangesWithoutLosingWork()
    {
        await using var sources = await HubSources.CreateAsync(Servers.Sqlite);
        await using var hub = await sources.CombineAsync();
        await using var channel = hub.OpenChannel();
        _ = await ChannelReader.RunAsync(channel, "CREATE TABLE mine AS SELECT id, amount FROM orders WHERE amount > 6");
        await hub.SelectAsync([sources.Choice(Orders, "sales"), sources.Choice(Regions, Regions)], CancellationToken.None);
        await Assert.That(await SessionReader.TextAsync(hub, "SELECT count(*) FROM mine JOIN sales ON sales.id = mine.id")).IsEqualTo("2");
        await Assert.That(async () => await SessionReader.TextAsync(hub, CountOrders)).Throws<Exception>();
        await hub.SelectAsync([], CancellationToken.None);
        await Assert.That(hub.Engine.Attachments.Items).IsEmpty();
        await Assert.That(await SessionReader.TextAsync(hub, "SELECT count(*) FROM mine")).IsEqualTo("2");
    }

    /// <summary>A table in memory is not read from its source again and can be discarded.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task LoadsAndDiscardsTables()
    {
        await using var sources = await HubSources.CreateAsync(Servers.Sqlite);
        await using var hub = await sources.CombineAsync();
        var orders = HubSources.Table(hub, Orders);
        var size = await HubSize.MeasureAsync(orders, CancellationToken.None);
        await Assert.That(size.Rows).IsEqualTo(HubSources.OrderRows);
        await Assert.That(size.IsRisky).IsFalse();
        await Assert.That(await hub.LoadAsync(orders, new Progress<long>(), CancellationToken.None)).IsEqualTo(HubSources.OrderRows);
        await Assert.That(hub.IsLoaded(orders)).IsTrue();
        _ = await SessionReader.TextAsync(sources.Relational, "INSERT INTO orders VALUES (9, 1, 1, '2026-01-01 00:00:00', 'late', 1)");
        await Assert.That(await SessionReader.TextAsync(hub, CountOrders)).IsEqualTo("3");
        await hub.UnloadAsync(orders, CancellationToken.None);
        await Assert.That(await SessionReader.TextAsync(hub, CountOrders)).IsEqualTo("4");
    }

    /// <summary>Statements that describe or create data work, and statements that would change a source are refused with an explanation.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ExplainsWhatIsNotPossible()
    {
        await using var sources = await HubSources.CreateAsync(Servers.Sqlite);
        await using var hub = await sources.CombineAsync();
        await Assert.That(await SessionReader.TextAsync(hub, "DESCRIBE orders")).Contains("customer_id");
        await Assert.That(await SessionReader.TextAsync(hub, "SUMMARIZE orders")).Contains(Amount);
        await Assert.That(await SessionReader.TextAsync(hub, "SELECT 'orders' AS orders -- from orders")).IsEqualTo(Orders);
        foreach (var sql in (string[])["DELETE FROM orders", "UPDATE orders SET note = 'x'", "INSERT INTO orders VALUES (1)", "DROP TABLE orders", "CREATE TABLE orders(id INTEGER)"])
        {
            var error = await Assert.That(async () => await SessionReader.TextAsync(hub, sql)).Throws<Exception>();
            await Assert.That(error!.Message).Contains(Orders);
        }

        await Assert.That(await SessionReader.TextAsync(sources.Relational, CountOrders)).IsEqualTo("3");
    }

    /// <summary>The catalog lists the combined tables, and any part of them can be read with filters and sorting.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ListsAndReadsTables()
    {
        await using var sources = await HubSources.CreateAsync(Servers.Sqlite);
        await using var hub = await sources.CombineAsync();
        _ = await SessionReader.TextAsync(hub, "CREATE TABLE mine(id INTEGER PRIMARY KEY)");
        var schema = (await SessionReader.ItemsAsync(hub, null))["main"];
        var items = await SessionReader.ItemsAsync(hub, schema);
        await Assert.That(items.Keys).IsEquivalentTo(["customers", "mine", Orders, Regions]);
        var table = await hub.DescribeAsync(items[Orders], CancellationToken.None);
        await Assert.That(table.RowKey).IsEquivalentTo(["id"]);
        await Assert.That(table.ReadOnlyReason).Contains("belongs to");
        await Assert.That(hub.Editor.Prepare(table)).IsSameReferenceAs(table);
        await using var reader = hub.OpenReader();
        var query = new TableQuery(table, [], [new(Amount, true)]);
        var rows = await reader.ReadAsync(query, 0, 1, CancellationToken.None);
        await Assert.That(rows[0][0]?.ToString()).IsEqualTo("1");
        await Assert.That(await reader.CountAsync(query, CancellationToken.None)).IsEqualTo(HubSources.OrderRows);
        var found = await hub.Catalog.SearchAsync("orders.amo", LargeRows, CancellationToken.None);
        await Assert.That(found[0].Name).IsEqualTo(Amount);
    }

    /// <summary>The functions that read the sources are neither listed nor proposed, unlike the macros of the user.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task HidesReadingFunctions()
    {
        const string macro = "twice";
        const string reading = "app_4";
        await using var sources = await HubSources.CreateAsync(Servers.Sqlite);
        await using var hub = await sources.CombineAsync();
        await Assert.That(await SessionReader.TextAsync(hub, $"SELECT function_type FROM reactivedb_functions() WHERE function_name = '{reading}'")).IsEqualTo("table");
        _ = await SessionReader.TextAsync(hub, $"CREATE MACRO {macro}(x) AS x * 2");
        var schema = (await SessionReader.ItemsAsync(hub, null))["main"];
        var items = await SessionReader.ItemsAsync(hub, schema);
        await Assert.That((await SessionReader.ItemsAsync(hub, items["Functions"])).Keys).IsEquivalentTo([macro]);
        var functions = await FunctionReader.ReadAsync(hub, CancellationToken.None);
        await Assert.That(functions.Find(macro)).IsNotNull();
        await Assert.That(functions.Find("sum")).IsNotNull();
        await Assert.That(functions.Find(reading)).IsNull();
    }
}
