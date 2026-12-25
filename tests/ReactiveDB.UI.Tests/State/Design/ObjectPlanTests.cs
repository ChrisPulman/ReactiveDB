// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.State;
using ReactiveDB.UI.State.Design;

namespace ReactiveDB.UI.Tests.State.Design;

/// <summary>Tests the statements that rename and delete entries, on every engine.</summary>
public sealed class ObjectPlanTests
{
    /// <summary>Table that others use.</summary>
    private const string Shops = "shops";

    /// <summary>Table that refers to the other one.</summary>
    private const string Orders = "orders";

    /// <summary>View of the table.</summary>
    private const string Names = "shop_names";

    /// <summary>View of the view.</summary>
    private const string Short = "short_names";

    /// <summary>Name of the index.</summary>
    private const string Index = "shops_city_idx";

    /// <summary>Name of the sequence.</summary>
    private const string Numbers = "invoice_numbers";

    /// <summary>Table with a condition, a default and a trigger.</summary>
    private const string Visits = "visits";

    /// <summary>Column of the index.</summary>
    private const string City = "city";

    /// <summary>New name of the function.</summary>
    private const string Gross = "gross";

    /// <summary>Digits before the decimal separator that the tests compare.</summary>
    private const int Digits = 2;

    /// <summary>Value that the sequence starts with.</summary>
    private const int First = 5;

    /// <summary>Verifies that what uses a table is listed and can be deleted together with it.</summary>
    /// <param name="source">Source name.</param>
    /// <returns>Completion of the test.</returns>
    [Test]
    [MethodDataSource(typeof(DesignSource), nameof(DesignSource.All))]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task TablesAreDeletedWithTheirUsers(string source) => DesignSource.OpenAsync(source, static async (session, schema) =>
    {
        await FillAsync(session, schema);
        var plan = await DropPlan.CreateAsync(session, new(CatalogKind.Table, Shops, schema), CancellationToken.None);
        await Assert.That(plan.Text).Contains("2 rows");
        await Assert.That(plan.LosesData).IsTrue();
        await Assert.That(plan.Warning).Contains(Orders);
        await Assert.That(plan.Warning).Contains(Names);
        await DesignRun.RunAsync(session, plan.Everything!, null, CancellationToken.None);
        await Assert.That(await RelationsAsync(session, schema)).IsEqualTo(Orders);
        await Assert.That((await session.DescribeAsync(new(CatalogKind.Table, Orders, schema), CancellationToken.None)).ForeignKeys).IsEmpty();
    });

    /// <summary>Verifies that the key of a numbered column can be deleted, which also stops the numbers unless the server cannot do that.</summary>
    /// <param name="source">Engine.</param>
    /// <returns>Completion of the test.</returns>
    [Test]
    [MethodDataSource(typeof(DesignSource), nameof(DesignSource.All))]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task NumberedKeysAreDeleted(string source) => DesignSource.OpenAsync(source, static async (session, schema) =>
    {
        var design = DesignSource.Start(session, schema, "tickets");
        _ = DesignSource.Add(design, "title");
        _ = await DesignSource.RunAsync(session, design);
        var table = await session.DescribeAsync(design.Current.Item, CancellationToken.None);
        var plan = await DropPlan.CreateAsync(session, CatalogEntries.Key(table, table.Keys[0]), CancellationToken.None);
        await DesignRun.RunAsync(session, plan.Steps, null, CancellationToken.None);
        table = await session.DescribeAsync(design.Current.Item, CancellationToken.None);
        await Assert.That(table.Keys).IsEmpty();
        await Assert.That(table.Columns[0].IsIdentity).IsEqualTo(session.Dialect == SqlDialects.SqlServer);
    });

    /// <summary>Verifies that rows nobody counted yet are not reported as missing before a schema is deleted.</summary>
    /// <param name="source">Engine.</param>
    /// <returns>Completion of the test.</returns>
    [Test]
    [MethodDataSource(typeof(DesignSource), nameof(DesignSource.All))]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task UncountedRowsAreUnknown(string source) => DesignSource.OpenAsync(source, static async (session, schema) =>
    {
        if (schema is null || (session.Dialect.Features & DialectFeatures.Schemas) == 0)
        {
            return;
        }

        await FillAsync(session, schema);
        var plan = await DropPlan.CreateAsync(session, new(CatalogKind.Schema, schema), CancellationToken.None);
        await Assert.That(plan.LosesData).IsTrue();
        await Assert.That(plan.Text).StartsWith($"{schema} has 2 tables with ");
        await Assert.That(plan.Text).DoesNotContain(" 0 rows");
    });

    /// <summary>Verifies that a schema is deleted with everything in it, although its entries need each other and another schema refers to it.</summary>
    /// <param name="source">Engine.</param>
    /// <returns>Completion of the test.</returns>
    [Test]
    [MethodDataSource(typeof(DesignSource), nameof(DesignSource.All))]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task SchemasAreDeletedWithTheirEntries(string source) => DesignSource.OpenAsync(source, static async (session, schema) =>
    {
        if (schema is null || (session.Dialect.Features & DialectFeatures.Schemas) == 0)
        {
            return;
        }

        const string guests = "guests";
        var old = session.Dialect == SqlDialects.Native ? "old_things" : $"{schema} ] old";
        await DesignRun.RunAsync(session, session.Dialect.Create(new SchemaObject(new(CatalogKind.Schema, old, old))), null, CancellationToken.None);
        await FillAsync(session, old);

        // ReactiveDB and MySQL delete no schema that another one refers to.
        var canRelease = session.Dialect == SqlDialects.PostgreSql || session.Dialect == SqlDialects.SqlServer;
        var reference = canRelease ? $", FOREIGN KEY (shop) REFERENCES {Relation(session, old, Shops)}(id)" : string.Empty;
        _ = await session.ExecuteAsync($"CREATE TABLE {Relation(session, schema, guests)}(id INTEGER PRIMARY KEY, shop INTEGER{reference})", CancellationToken.None);
        if (session.Dialect == SqlDialects.SqlServer)
        {
            _ = await session.ExecuteAsync(Connected(name => Relation(session, old, name)), CancellationToken.None);
        }

        var plan = await DropPlan.CreateAsync(session, new(CatalogKind.Schema, old, old), CancellationToken.None);
        await Assert.That(plan.LosesData).IsTrue();
        await DesignRun.RunAsync(session, plan.Steps, null, CancellationToken.None);
        await Assert.That(DesignCatalog.Names(await DesignCatalog.SchemasAsync(session, null, CancellationToken.None))).DoesNotContain(old);
        await Assert.That((await session.DescribeAsync(new(CatalogKind.Table, guests, schema), CancellationToken.None)).ForeignKeys).IsEmpty();
    });

    /// <summary>Verifies that parts of a table can be deleted.</summary>
    /// <param name="source">Source name.</param>
    /// <returns>Completion of the test.</returns>
    [Test]
    [MethodDataSource(typeof(DesignSource), nameof(DesignSource.All))]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task PartsAreDeleted(string source) => DesignSource.OpenAsync(source, static async (session, schema) =>
    {
        await FillAsync(session, schema);
        var orders = new CatalogItem(CatalogKind.Table, Orders, schema);
        var stored = await session.DescribeAsync(orders, CancellationToken.None);
        await DropAsync(session, CatalogEntries.ForeignKey(stored, stored.ForeignKeys[0]));
        await DropAsync(session, new(CatalogKind.Index, Index, schema) { Owner = Shops });
        await DropAsync(session, new(CatalogKind.Column, City, schema) { Owner = Shops });
        await Assert.That((await session.DescribeAsync(orders, CancellationToken.None)).ForeignKeys).IsEmpty();
        var shops = await session.DescribeAsync(orders with { Name = Shops }, CancellationToken.None);
        await Assert.That((SqlList.Join(shops.Columns, static column => column.Name), shops.Indexes.Count)).IsEqualTo(("id, name", 0));
        await Assert.That(async () => await DropAsync(session, new(CatalogKind.Index, Index, schema) { Owner = Shops })).Throws<ArgumentException>();
    });

    /// <summary>Verifies that tables, views, columns and indexes get another name.</summary>
    /// <param name="source">Source name.</param>
    /// <returns>Completion of the test.</returns>
    [Test]
    [MethodDataSource(typeof(DesignSource), nameof(DesignSource.All))]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task EntriesAreRenamed(string source) => DesignSource.OpenAsync(source, static async (session, schema) =>
    {
        await FillAsync(session, schema);
        await RenameAsync(session, new(CatalogKind.View, Short, schema), "brief_names");
        await RenameAsync(session, new(CatalogKind.Column, City, schema) { Owner = Shops }, "town");
        await RenameAsync(session, new(CatalogKind.Index, Index, schema) { Owner = Shops }, "shops_town_idx");
        await RenameAsync(session, new(CatalogKind.Table, Orders, schema), "purchases");
        await Assert.That(await RelationsAsync(session, schema)).IsEqualTo("brief_names, purchases, shop_names, shops");
        var shops = await session.DescribeAsync(new(CatalogKind.Table, Shops, schema), CancellationToken.None);
        await Assert.That((shops.Column("town") is not null, shops.Indexes[0].Name, shops.Indexes[0].Parts[0])).IsEqualTo((true, "shops_town_idx", "town"));
        await Assert.That((await RenamePlan.CreateAsync(session, shops.Item, CancellationToken.None)).Write(Shops)).IsEmpty();
    });

    /// <summary>Verifies that a sequence keeps its place when its name or its settings change.</summary>
    /// <param name="source">Source name.</param>
    /// <returns>Completion of the test.</returns>
    [Test]
    [MethodDataSource(typeof(DesignSource), nameof(DesignSource.All))]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task SequencesKeepCounting(string source) => DesignSource.OpenAsync(source, static async (session, schema) =>
    {
        if (!HasSequences(session))
        {
            return;
        }

        var item = new CatalogItem(CatalogKind.Sequence, Numbers, schema);
        await DesignRun.RunAsync(session, session.Dialect.Create(new SchemaObject(item) { Sequence = new(First) }), null, CancellationToken.None);
        await Assert.That(await NextAsync(session, item)).IsEqualTo("5");
        await RenameAsync(session, item, "bill_numbers");
        var renamed = item with { Name = "bill_numbers" };

        // MariaDB leaves out the numbers that it had reserved.
        await Assert.That(long.Parse((await NextAsync(session, renamed))!, System.Globalization.CultureInfo.InvariantCulture)).IsGreaterThan(First);
        var details = (await session.Catalog!.SequenceAsync(renamed, CancellationToken.None))!;
        const int next = 40;
        const int step = 10;
        var steps = SequenceSteps.Change(session.Dialect, details, renamed, SequenceSteps.Read(details) with { Increment = step }, next);
        await DesignRun.RunAsync(session, steps, null, CancellationToken.None);
        await Assert.That(await NextAsync(session, renamed)).IsEqualTo("40");
        await Assert.That(await NextAsync(session, renamed)).IsEqualTo("50");
        await DropAsync(session, renamed);
        await Assert.That(await DesignCatalog.ProgramsAsync(session, schema is null ? null : new(CatalogKind.Schema, schema), CatalogKind.Sequence, CancellationToken.None)).IsEmpty();
    });

    /// <summary>Verifies that functions are created, renamed and deleted.</summary>
    /// <param name="source">Source name.</param>
    /// <returns>Completion of the test.</returns>
    [Test]
    [MethodDataSource(typeof(DesignSource), nameof(DesignSource.All))]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task FunctionsAreRenamed(string source) => DesignSource.OpenAsync(source, static async (session, schema) =>
    {
        if (!DesignAccess.Has(session, DialectFeatures.Routines | DialectFeatures.Macros))
        {
            return;
        }

        var item = new CatalogItem(CatalogKind.Routine, "with_tax", schema);
        var created = session is NativeSession
            ? new SchemaObject(item) { Routine = new(RoutineText.Parameters("price DECIMAL"), "price * 1.2") }
            : new SchemaObject(item) { Definition = RoutineText.Template(session.Dialect, item, RoutineText.Function) };
        await DesignRun.RunAsync(session, session.Dialect.Create(created), null, CancellationToken.None);
        var stored = await RoutineAsync(session, schema, item.Name);
        await RenameAsync(session, stored!, Gross);
        var renamed = await RoutineAsync(session, schema, Gross);
        var name = session is NativeSession ? Gross : session.Dialect.Relation(renamed!);
        await Assert.That((await DesignSource.ValueAsync(session, $"SELECT {name}(10)"))![..Digits]).IsEqualTo("12");
        await DropAsync(session, renamed!);
        await Assert.That(await RoutineAsync(session, schema, Gross)).IsNull();
        await Assert.That(await RoutineAsync(session, schema, item.Name)).IsNull();
    });

    /// <summary>Verifies that all rows are deleted, and that ReactiveDB can restore them.</summary>
    /// <param name="source">Source name.</param>
    /// <returns>Completion of the test.</returns>
    [Test]
    [MethodDataSource(typeof(DesignSource), nameof(DesignSource.All))]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task RowsAreDeleted(string source) => DesignSource.OpenAsync(source, static async (session, schema) =>
    {
        await FillAsync(session, schema);
        var table = await session.DescribeAsync(new(CatalogKind.Table, Orders, schema), CancellationToken.None);
        var count = $"SELECT COUNT(*) FROM {session.Dialect.Relation(table.Item)}";
        await RowRemoval.RunAsync(session, table, [RowRemoval.Write(session.Dialect, table)], new Progress<WorkProgress>(), CancellationToken.None);
        await Assert.That(await DesignSource.ValueAsync(session, count)).IsEqualTo("0");
        await Assert.That(RowRemoval.CanUndo(session, table)).IsEqualTo(session is NativeSession);
        if (session is NativeSession native)
        {
            _ = await native.Undo.UndoAsync(native.Undo.Entries.Value[0], CancellationToken.None);
            await Assert.That(await DesignSource.ValueAsync(session, count)).IsEqualTo("1");
        }

        var shops = await session.DescribeAsync(table.Item with { Name = Shops }, CancellationToken.None);
        await Assert.That(RowRemoval.Write(session.Dialect, shops).Sql).StartsWith(session is NativeSession ? "TRUNCATE" : "DELETE");
    });

    /// <summary>Creates two tables with an index and two views.</summary>
    /// <param name="session">Source.</param>
    /// <param name="schema">Schema.</param>
    /// <returns>Completion of the statements.</returns>
    private static async Task FillAsync(IDataSession session, string? schema)
    {
        var (shops, orders) = (Relation(session, schema, Shops), Relation(session, schema, Orders));
        string[] statements =
        [
            $"CREATE TABLE {shops}(id INTEGER PRIMARY KEY, name VARCHAR(40), city VARCHAR(40))",
            $"CREATE INDEX {Index} ON {shops}(city)",
            $"CREATE TABLE {orders}(id INTEGER PRIMARY KEY, shop INTEGER, FOREIGN KEY (shop) REFERENCES {shops}(id))",
            $"INSERT INTO {shops} VALUES (1, 'Corner', 'Oslo'), (2, 'Market', 'Rome')",
            $"INSERT INTO {orders} VALUES (1, 2)",
            $"CREATE VIEW {Relation(session, schema, Names)} AS SELECT id, name FROM {shops}",
            $"CREATE VIEW {Relation(session, schema, Short)} AS SELECT name FROM {Relation(session, schema, Names)}",
        ];
        foreach (var statement in statements)
        {
            _ = await session.ExecuteAsync(statement, CancellationToken.None);
        }
    }

    /// <summary>Writes entries that need each other: tables in a circle, a condition with a function, a default with a sequence, and a view and a function that are bound to a table.</summary>
    /// <param name="name">Writes a name with its schema.</param>
    /// <returns>Batches for SQL Server.</returns>
    private static string Connected(Func<string, string> name) => $"""
        CREATE FUNCTION {name("is_valid")}(@id int) RETURNS int AS BEGIN RETURN CASE WHEN @id > 0 THEN 1 ELSE 0 END END
        GO
        CREATE SEQUENCE {name(Numbers)} START WITH 5;
        CREATE TABLE {name(Visits)} (number int DEFAULT (NEXT VALUE FOR {name(Numbers)}), id int PRIMARY KEY CHECK ({name("is_valid")}(id) = 1));
        ALTER TABLE {name(Shops)} ADD best int NULL CONSTRAINT [best ]] shop] FOREIGN KEY REFERENCES {name(Orders)}(id);
        GO
        CREATE FUNCTION {name("some_shops")}() RETURNS TABLE WITH SCHEMABINDING AS RETURN SELECT id FROM {name(Shops)}
        GO
        CREATE VIEW {name("all_shops")} WITH SCHEMABINDING AS SELECT id FROM {name("some_shops")}()
        GO
        CREATE PROCEDURE {name("clean")} AS DELETE FROM {name(Visits)}
        GO
        CREATE TRIGGER {name("cleaned")} ON {name(Visits)} AFTER DELETE AS SELECT id FROM {name("all_shops")}
        """;

    /// <summary>Writes the name of a relation. SQLite accepts no schema in references and after the table of an index.</summary>
    /// <param name="session">Source.</param>
    /// <param name="schema">Schema.</param>
    /// <param name="name">Relation name.</param>
    /// <returns>The name as SQL text.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string Relation(IDataSession session, string? schema, string name) => session.Dialect == SqlDialects.Sqlite ? name : session.Dialect.Relation(new(CatalogKind.Table, name, schema));

    /// <summary>Deletes an entry.</summary>
    /// <param name="session">Source.</param>
    /// <param name="item">Entry.</param>
    /// <returns>Completion of the statements.</returns>
    private static async Task DropAsync(IDataSession session, CatalogItem item)
    {
        var plan = await DropPlan.CreateAsync(session, item, CancellationToken.None);
        await DesignRun.RunAsync(session, plan.Steps, null, CancellationToken.None);
    }

    /// <summary>Renames an entry.</summary>
    /// <param name="session">Source.</param>
    /// <param name="item">Entry.</param>
    /// <param name="name">New name.</param>
    /// <returns>Completion of the statements.</returns>
    private static async Task RenameAsync(IDataSession session, CatalogItem item, string name)
    {
        await Assert.That(RenamePlan.Fits(session, item)).IsTrue();
        var plan = await RenamePlan.CreateAsync(session, item, CancellationToken.None);
        await DesignRun.RunAsync(session, plan.Write(name), null, CancellationToken.None);
    }

    /// <summary>Lists the tables and views of the schema.</summary>
    /// <param name="session">Source.</param>
    /// <param name="schema">Schema.</param>
    /// <returns>The names in order.</returns>
    private static async Task<string> RelationsAsync(IDataSession session, string? schema)
    {
        var names = new List<string>();
        foreach (var item in await DesignCatalog.RelationsAsync(session, new(CatalogKind.Table, Shops, schema), static _ => true, CancellationToken.None))
        {
            if (item.Schema == schema || session.Dialect == SqlDialects.Sqlite)
            {
                names.Add(item.Name);
            }
        }

        names.Sort(StringComparer.Ordinal);
        return string.Join(", ", names);
    }

    /// <summary>Finds a function.</summary>
    /// <param name="session">Source.</param>
    /// <param name="schema">Schema.</param>
    /// <param name="name">Function name.</param>
    /// <returns>The function, or null.</returns>
    private static async Task<CatalogItem?> RoutineAsync(IDataSession session, string? schema, string name)
    {
        foreach (var item in await DesignCatalog.ProgramsAsync(session, schema is null ? null : new(CatalogKind.Schema, schema), CatalogKind.Routine, CancellationToken.None))
        {
            if (item.Name == name)
            {
                return item;
            }
        }

        return null;
    }

    /// <summary>Reports whether a source has sequences.</summary>
    /// <param name="session">Source.</param>
    /// <returns>Whether it has.</returns>
    private static bool HasSequences(IDataSession session) => DesignAccess.Has(session, DialectFeatures.Sequences) || session is ProviderSession { IsMariaDb: true };

    /// <summary>Takes a number from a sequence.</summary>
    /// <param name="session">Source.</param>
    /// <param name="item">Sequence.</param>
    /// <returns>The number as text.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static Task<string?> NextAsync(IDataSession session, CatalogItem item)
    {
        var name = session is NativeSession ? item.Name : session.Dialect.Relation(item);
        return DesignSource.ValueAsync(session, session.Dialect switch
        {
            var dialect when dialect == SqlDialects.MySql => $"SELECT NEXTVAL({name})",
            var dialect when dialect == SqlDialects.SqlServer => $"SELECT NEXT VALUE FOR {name}",
            _ => $"SELECT nextval('{name}')",
        });
    }
}
