// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Tests.Data.Schema;

/// <summary>Checks views, sequences, schemas, routines, triggers and removal on real databases.</summary>
public sealed class DialectObjectTests
{
    /// <summary>Rows of the test table.</summary>
    private const string AllRows = "6";

    /// <summary>First value of a sequence.</summary>
    private const long First = 5;

    /// <summary>First difference between values.</summary>
    private const long Narrow = 2;

    /// <summary>Changed difference between values.</summary>
    private const long Step = 10;

    /// <summary>First largest value.</summary>
    private const long Small = 100;

    /// <summary>Changed largest value.</summary>
    private const long Large = 1000;

    /// <summary>Views are created, changed, renamed and removed.</summary>
    /// <param name="engine">Engine.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(DialectEngine.Native)]
    [Arguments(DialectEngine.Sqlite)]
    [Arguments(DialectEngine.PostgreSql)]
    [Arguments(DialectEngine.MySql)]
    [Arguments(DialectEngine.SqlServer)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ViewsChange(DialectEngine engine) => DialectServer.OpenAsync(engine, static async source =>
    {
        var table = await DialectItems.OpenAsync(source);
        var relation = source.Dialect.Relation(table.Item);
        var item = source.Table("item_names") with { Kind = CatalogKind.View };
        var view = new TableModel(item, [table.Columns[0]], [], [], [], []) { Definition = $"SELECT id FROM {relation};" };
        await source.RunAsync(source.Dialect.Create(view));
        await Assert.That(await CountAsync(source, item)).IsEqualTo(AllRows);
        var wider = view with { Columns = [table.Columns[0], table.Columns[1]], Definition = $"SELECT id, name FROM {relation} WHERE id > 2" };
        await source.RunAsync(source.Dialect.Alter(view, wider));
        await Assert.That(await CountAsync(source, item)).IsEqualTo("4");
        await source.RunAsync(source.Dialect.Alter(wider, view));
        await Assert.That(await CountAsync(source, item)).IsEqualTo(AllRows);
        var renamed = view with { Item = item with { Name = "item_keys" } };
        await source.RunAsync(source.Dialect.Alter(view, renamed));
        await Assert.That(await CountAsync(source, renamed.Item)).IsEqualTo(AllRows);
        await Assert.That(await source.TryAsync($"DROP VIEW {source.Dialect.Relation(item)}")).IsNotNull();
        await Assert.That(source.Dialect.Alter(renamed, renamed)).IsEmpty();
        var stored = renamed with { Definition = $"CREATE VIEW {source.Dialect.Relation(renamed.Item)} AS SELECT id FROM {relation}" };
        await source.RunAsync(source.Dialect.Alter(stored, stored with { Item = item }));
        await Assert.That(await CountAsync(source, item)).IsEqualTo(AllRows);
        await source.RunAsync([source.Dialect.Drop(item)]);
        await Assert.That(await source.TryAsync($"DROP VIEW {source.Dialect.Relation(item)}")).IsNotNull();
    });

    /// <summary>Sequences are created, changed, renamed and removed.</summary>
    /// <param name="engine">Engine.</param>
    /// <param name="next">Value after the change. ReactiveDB replaces the sequence, which starts again.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(DialectEngine.Native, "5")]
    [Arguments(DialectEngine.PostgreSql, "17")]
    [Arguments(DialectEngine.SqlServer, "17")]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task SequencesChange(DialectEngine engine, string next) => DialectServer.OpenAsync(engine, async source =>
    {
        var item = new CatalogItem(CatalogKind.Sequence, "counter", engine is DialectEngine.Native ? null : source.Schema);
        var sequence = new SchemaObject(item) { Sequence = new(First, Narrow, Maximum: Small) };
        await source.RunAsync(source.Dialect.Create(sequence));
        await Assert.That(await NextAsync(source, item)).IsEqualTo("5");
        await Assert.That(await NextAsync(source, item)).IsEqualTo("7");
        var changed = sequence with { Sequence = new(First, Step, Maximum: Large, Cycles: true) };
        var steps = source.Dialect.Alter(sequence, changed);
        await source.RunAsync(steps);
        await Assert.That(await NextAsync(source, item)).IsEqualTo(next);
        await Assert.That(steps[0].LosesData).IsEqualTo(engine is DialectEngine.Native);
        var renamed = changed with { Item = item with { Name = "numbers" } };
        await source.RunAsync(source.Dialect.Alter(changed, renamed));
        await Assert.That(await NextAsync(source, renamed.Item)).IsNotNull();
        await Assert.That(source.Dialect.Alter(renamed, renamed)).IsEmpty();
        await source.RunAsync([source.Dialect.Drop(renamed.Item)]);
        await Assert.That(await source.TryAsync($"DROP SEQUENCE {source.Dialect.Relation(renamed.Item)}")).IsNotNull();
    });

    /// <summary>Schemas are created and removed together with their tables.</summary>
    /// <param name="engine">Engine.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(DialectEngine.Native)]
    [Arguments(DialectEngine.PostgreSql)]
    [Arguments(DialectEngine.MySql)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task SchemasChange(DialectEngine engine) => DialectServer.OpenAsync(engine, static async source =>
    {
        var name = DialectServer.CreateName();
        var schema = new SchemaObject(new(CatalogKind.Schema, name, name));
        await source.RunAsync(source.Dialect.Create(schema));
        var table = DialectItems.Create(source with { Schema = name });
        await source.RunAsync(source.Dialect.Create(table));
        await Assert.That(await CountAsync(source, table.Item)).IsEqualTo("0");
        await Assert.That(source.Dialect.Alter(schema, schema)).IsEmpty();
        var step = source.Dialect.Drop(schema.Item);
        await source.RunAsync([step]);
        await Assert.That(step.LosesData).IsTrue();
        await Assert.That(await source.TryAsync($"DROP TABLE {source.Dialect.Relation(table.Item)}")).IsNotNull();
    });

    /// <summary>SQL Server only removes schemas that are empty, which the step says.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task SqlServerSchemasAreEmptiedFirst() => DialectServer.OpenAsync(DialectEngine.SqlServer, static async source =>
    {
        const string name = "odd ]schema";
        var schema = new SchemaObject(new(CatalogKind.Schema, name, name));
        await source.RunAsync(source.Dialect.Create(schema));
        var table = DialectItems.Create(source with { Schema = name });
        await source.RunAsync(source.Dialect.Create(table));
        await Assert.That(await CountAsync(source, table.Item)).IsEqualTo("0");
        await Assert.That(source.Dialect.Alter(schema, schema)).IsEmpty();
        var step = source.Dialect.Drop(schema.Item);
        await Assert.That(step.Summary).Contains("empty schema");
        await Assert.That(step.LosesData).IsFalse();
        await Assert.That(await source.TryAsync(step.Sql)).IsNotNull();
        await source.RunAsync([source.Dialect.Drop(table.Item), step]);
        await Assert.That(await source.TryAsync(step.Sql)).IsNotNull();
    });

    /// <summary>PostgreSQL renames schemas, and the others say that they cannot.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SchemasAreRenamedWhereItIsPossible()
    {
        var before = new SchemaObject(new(CatalogKind.Schema, "old", "old"));
        var after = new SchemaObject(new(CatalogKind.Schema, "new", "new"));
        await Assert.That(SqlDialects.PostgreSql.Alter(before, after)[0].Sql).IsEqualTo("ALTER SCHEMA \"old\" RENAME TO \"new\"");
        foreach (var dialect in (ISqlDialect[])[SqlDialects.Native, SqlDialects.MySql, SqlDialects.SqlServer])
        {
            var error = Assert.Throws<ArgumentException>(() => _ = dialect.Alter(before, after));
            await Assert.That(error.Message).Contains("cannot rename a");
        }
    }

    /// <summary>Functions of the ReactiveDB engine are created, replaced and removed.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task MacrosChange() => DialectServer.OpenAsync(DialectEngine.Native, static async source =>
    {
        var item = new CatalogItem(CatalogKind.Routine, "scaled", source.Schema);
        var routine = new SchemaObject(item) { Routine = new([new("value"), new("factor", Default: "2")], "value * factor") };
        await source.RunAsync(source.Dialect.Create(routine));
        await Assert.That(await source.ValueAsync("SELECT scaled(4)")).IsEqualTo("8");
        var changed = routine with { Routine = new([new("value")], "value + 1") };
        await source.RunAsync(source.Dialect.Alter(routine, changed));
        await Assert.That(await source.ValueAsync("SELECT scaled(4)")).IsEqualTo("5");
        var table = changed with { Routine = new([new("size")], "SELECT n FROM (VALUES (1), (2), (3), (4)) AS v(n) WHERE n <= size", true), Item = item with { Name = "numbers" } };
        await source.RunAsync(source.Dialect.Create(table));
        await Assert.That(await source.ValueAsync("SELECT count(*) FROM numbers(3)")).IsEqualTo("3");
        await source.RunAsync([source.Dialect.Drop(item)]);
        await Assert.That(await source.TryAsync("DROP MACRO scaled")).IsNotNull();
    });

    /// <summary>Triggers are created, replaced and removed.</summary>
    /// <param name="engine">Engine.</param>
    /// <param name="action">Text between the table name and the assigned value.</param>
    /// <param name="end">Text after the assigned value.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(DialectEngine.Sqlite, "FOR EACH ROW BEGIN UPDATE customers SET name = '", "' WHERE id = NEW.id; END")]
    [Arguments(DialectEngine.MySql, "FOR EACH ROW SET NEW.name = '", "'")]
    [Arguments(DialectEngine.SqlServer, "AS SET NOCOUNT ON; UPDATE c SET name = '", "' FROM customers AS c JOIN inserted AS i ON i.id = c.id")]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task TriggersChange(DialectEngine engine, string action, string end) => DialectServer.OpenAsync(engine, async source =>
    {
        var table = DialectTables.Find(source, DialectTables.Customers);
        await source.RunAsync(source.Dialect.Create(table));
        var item = new CatalogItem(CatalogKind.Trigger, "set_name", source.Schema) { Owner = table.Item.Name };
        var moment = engine is DialectEngine.Sqlite ? "AFTER" : "BEFORE";
        var target = engine is DialectEngine.Sqlite ? table.Item.Name : source.Dialect.Relation(table.Item);
        var occasion = engine is DialectEngine.SqlServer ? $"ON {target} AFTER INSERT" : $"{moment} INSERT ON {target}";
        var start = $"CREATE TRIGGER {source.Dialect.Relation(item)} {occasion} {action}";
        var trigger = new SchemaObject(item) { Definition = $"{start}one{end};" };
        await source.RunAsync(source.Dialect.Create(trigger));
        await source.RunAsync(source.Dialect.Alter(trigger, trigger with { Definition = $"{start}two{end}" }));
        await source.Run($"INSERT INTO {source.Dialect.Relation(table.Item)} (id, name) VALUES (1, 'x')");
        await Assert.That(await source.ValueAsync($"SELECT name FROM {source.Dialect.Relation(table.Item)}")).IsEqualTo("two");
        await Assert.That(source.Dialect.Alter(trigger, trigger)).IsEmpty();
        await source.RunAsync([source.Dialect.Drop(item)]);
        await Assert.That(await source.TryAsync($"DROP TRIGGER {source.Dialect.Relation(item)}")).IsNotNull();
    });

    /// <summary>Views, functions and procedures of SQL Server keep their rights when they change or get another name.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task SqlServerRightsStay() => DialectServer.OpenAsync(DialectEngine.SqlServer, static async source =>
    {
        const string count = "SELECT COUNT(*) FROM sys.database_permissions AS p JOIN sys.objects AS o ON o.object_id = p.major_id WHERE p.class = 1 AND o.name LIKE '% kept'";
        var function = new CatalogItem(CatalogKind.Routine, "is ]kept", source.Schema);
        var procedure = function with { Name = "work" };
        var view = new TableModel(source.Table("rows") with { Kind = CatalogKind.View }, [], [], [], [], []) { Definition = "SELECT 1 AS a" };
        var stored = new SchemaObject(function) { Definition = $"CREATE FUNCTION {source.Dialect.Relation(function)}(@a int) RETURNS int AS BEGIN RETURN @a END" };
        var work = new SchemaObject(procedure) { Definition = $"CREATE PROCEDURE {source.Dialect.Relation(procedure)} AS SELECT 1 AS a" };
        await source.RunAsync([.. source.Dialect.Create(view), .. source.Dialect.Create(stored), .. source.Dialect.Create(work)]);
        foreach (var right in (string[])[$"EXECUTE ON {source.Dialect.Relation(function)}", $"EXECUTE ON {source.Dialect.Relation(procedure)}", $"SELECT ON {source.Dialect.Relation(view.Item)}"])
        {
            await source.Run($"GRANT {right} TO public");
        }

        var newFunction = function with { Name = "twice ] kept" };
        var newProcedure = function with { Name = "work kept" };
        var newView = view with { Item = view.Item with { Name = "rows kept" }, Definition = "SELECT 2 AS a" };
        await source.RunAsync(
        [
            .. source.Dialect.Alter(view, newView),
            .. source.Dialect.Alter(stored, new(newFunction) { Definition = $"CREATE FUNCTION {source.Dialect.Relation(newFunction)}(@a int) RETURNS int AS BEGIN RETURN @a * 2 END" }),
            .. source.Dialect.Alter(work, new(newProcedure) { Definition = $"CREATE PROCEDURE {source.Dialect.Relation(newProcedure)} AS SELECT 2 AS a" }),
        ]);
        await Assert.That(await source.ValueAsync(count)).IsEqualTo("3");
        await Assert.That(await source.ValueAsync($"SELECT a + {source.Dialect.Relation(newFunction)}(4) FROM {source.Dialect.Relation(newView.Item)}")).IsEqualTo("10");
    });

    /// <summary>PostgreSQL functions are replaced in place, and triggers name their table when they are removed.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task PostgreSqlRoutinesChange() => DialectServer.OpenAsync(DialectEngine.PostgreSql, static async source =>
    {
        var table = DialectTables.Find(source, DialectTables.Customers);
        await source.RunAsync(source.Dialect.Create(table));
        var item = new CatalogItem(CatalogKind.Routine, "set_name", source.Schema);
        var function = source.Dialect.Relation(item);
        var start = $"CREATE OR REPLACE FUNCTION {function}() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN NEW.name := '";
        var routine = new SchemaObject(item) { Definition = $"{start}one'; RETURN NEW; END $$" };
        await source.RunAsync(source.Dialect.Create(routine));
        var trigger = new SchemaObject(new(CatalogKind.Trigger, "before_insert", source.Schema) { Owner = table.Item.Name })
        {
            Definition = $"CREATE TRIGGER before_insert BEFORE INSERT ON {source.Dialect.Relation(table.Item)} FOR EACH ROW EXECUTE FUNCTION {function}()",
        };
        await source.RunAsync(source.Dialect.Create(trigger));
        var steps = source.Dialect.Alter(routine, routine with { Definition = $"{start}two'; RETURN NEW; END $$" });
        await Assert.That(steps.Count).IsEqualTo(1);
        await source.RunAsync(steps);
        await source.Run($"INSERT INTO {source.Dialect.Relation(table.Item)} (id, name) VALUES (1, 'x')");
        await Assert.That(await source.ValueAsync($"SELECT name FROM {source.Dialect.Relation(table.Item)}")).IsEqualTo("two");
        await source.RunAsync([source.Dialect.Drop(trigger.Item), source.Dialect.Drop(item)]);
        await Assert.That(await source.TryAsync($"DROP FUNCTION {function}")).IsNotNull();
    });

    /// <summary>Single parts of a table are removed, or the message says what to do instead.</summary>
    /// <param name="engine">Engine.</param>
    /// <param name="refused">Kinds that need the design of the table.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(DialectEngine.Native, "Check ForeignKey")]
    [Arguments(DialectEngine.Sqlite, "ForeignKey Key")]
    [Arguments(DialectEngine.PostgreSql, "")]
    [Arguments(DialectEngine.MySql, "")]
    [Arguments(DialectEngine.SqlServer, "")]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task PartsAreRemoved(DialectEngine engine, string refused) => DialectServer.OpenAsync(engine, async source =>
    {
        foreach (var table in DialectTables.Create(source))
        {
            await source.RunAsync(source.Dialect.Create(table));
        }

        var orders = DialectTables.Find(source, DialectTables.Orders);
        CatalogItem[] parts =
        [
            Part(source, CatalogKind.ForeignKey, orders.ForeignKeys[0].Name!),
            Part(source, CatalogKind.Index, orders.Indexes[0].Name),
            Part(source, CatalogKind.Check, orders.Checks[0].Name!),
            Part(source, CatalogKind.Key, orders.Keys[1].Name!),
            Part(source, CatalogKind.Column, DialectTables.Note),
        ];
        foreach (var part in parts)
        {
            if (Array.Exists(refused.Split(' '), part.Kind.ToString().Equals))
            {
                var error = Assert.Throws<ArgumentException>(() => _ = source.Dialect.Drop(part));
                await Assert.That(error.Message).Contains($"Open the design of {DialectTables.Orders}");
                continue;
            }

            var step = source.Dialect.Drop(part);
            await source.RunAsync([step]);
            await Assert.That(step.LosesData).IsEqualTo(part.Kind is CatalogKind.Column);
        }

        var stored = (await source.Read(orders.Item))!;
        await Assert.That(stored.Column(DialectTables.Note)).IsNull();
        await Assert.That(stored.Indexes).IsEmpty();
        await source.RunAsync([source.Dialect.Drop(source.Table(DialectTables.Lines))]);
        await Assert.That(await source.Read(source.Table(DialectTables.Lines))).IsNull();
    });

    /// <summary>Counts the rows of a relation.</summary>
    /// <param name="source">Source.</param>
    /// <param name="item">Relation.</param>
    /// <returns>The number.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static Task<string?> CountAsync(DialectSource source, CatalogItem item) => source.ValueAsync($"SELECT count(*) FROM {source.Dialect.Relation(item)}");

    /// <summary>Takes the next value of a sequence.</summary>
    /// <param name="source">Source.</param>
    /// <param name="item">Sequence.</param>
    /// <returns>The value.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static Task<string?> NextAsync(DialectSource source, CatalogItem item)
    {
        var name = item.Schema is null ? item.Name : source.Dialect.Relation(item);
        return source.ValueAsync(ReferenceEquals(source.Dialect, SqlDialects.SqlServer) ? $"SELECT NEXT VALUE FOR {name}" : $"SELECT nextval('{name}')");
    }

    /// <summary>Names a part of the orders.</summary>
    /// <param name="source">Source.</param>
    /// <param name="kind">Kind.</param>
    /// <param name="name">Name.</param>
    /// <returns>The entry.</returns>
    private static CatalogItem Part(DialectSource source, CatalogKind kind, string name) => new(kind, name, source.Schema) { Owner = DialectTables.Orders };
}
