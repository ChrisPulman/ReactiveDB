// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.State.Design;
using ReactiveDB.UI.Tests.Data;

namespace ReactiveDB.UI.Tests.State.Design;

/// <summary>Tests writing table designs to real sources.</summary>
public sealed class DesignStepsTests
{
    /// <summary>Table of the tests.</summary>
    private const string Table = "visitors";

    /// <summary>Name of a text column.</summary>
    private const string Name = "name";

    /// <summary>Name of a column with dates.</summary>
    private const string Created = "created_at";

    /// <summary>Table that is made like another one.</summary>
    private const string Copy = "guests";

    /// <summary>Column with the name of a keyword.</summary>
    private const string Keyword = "order";

    /// <summary>Rows that the tests add.</summary>
    private const int Rows = 2;

    /// <summary>Columns of the table.</summary>
    private const int ColumnCount = 3;

    /// <summary>Verifies that new tables number their rows on their own and that stored tables can be changed.</summary>
    /// <param name="source">Source name.</param>
    /// <returns>Completion of the test.</returns>
    [Test]
    [MethodDataSource(typeof(DesignSource), nameof(DesignSource.All))]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task TablesAreCreatedAndChanged(string source) => DesignSource.OpenAsync(source, static async (session, schema) =>
    {
        var design = DesignSource.Start(session, schema, Table);
        _ = DesignSource.Add(design, Name);
        _ = DesignSource.Add(design, Created);
        design.Edit(null, table => DesignEdits.AddColumn(table, table.Columns.Count, design.Dialect.Types));
        _ = await DesignSource.RunAsync(session, design);
        var relation = session.Dialect.Relation(design.Current.Item);
        for (var row = 0; row < Rows; row++)
        {
            _ = await session.ExecuteAsync($"INSERT INTO {relation} (name) VALUES ('row')", CancellationToken.None);
        }

        await Assert.That(await DesignSource.ValueAsync(session, $"SELECT MAX(id) FROM {relation}")).IsEqualTo("2");
        var stored = await session.DescribeAsync(design.Current.Item, CancellationToken.None);
        await Assert.That(stored.Columns.Count).IsEqualTo(ColumnCount);
        await Assert.That(DesignEdits.IsNumbered(stored.Columns[0])).IsTrue();

        var change = new TableDesign(session.Dialect, stored, stored);
        change.Edit(null, table => DesignEdits.Rename(table, 1, "title", change.Dialect));
        var added = DesignSource.Add(change, "note");
        change.Edit(null, static table => DesignEdits.RemoveColumn(table, DesignEdits.IndexOf(table.Columns, static column => column.Name == Created)));
        var steps = await DesignSource.RunAsync(session, change);
        await Assert.That(DesignEdits.IndexOf(steps, static step => step.LosesData)).IsGreaterThanOrEqualTo(0);
        await Assert.That(added).IsEqualTo(ColumnCount);
        var changed = await session.DescribeAsync(stored.Item, CancellationToken.None);
        await Assert.That(SqlList.Join(changed.Columns, static column => column.Name)).IsEqualTo("id, title, note");
        await Assert.That(await DesignSource.ValueAsync(session, $"SELECT COUNT(*) FROM {relation} WHERE title = 'row'")).IsEqualTo("2");
        await Assert.That(DesignSteps.Write(session.Dialect, changed, changed, [])).IsEmpty();
    });

    /// <summary>Verifies that a copy of a definition can be created and compares equal.</summary>
    /// <param name="source">Source name.</param>
    /// <returns>Completion of the test.</returns>
    [Test]
    [MethodDataSource(typeof(DesignSource), nameof(DesignSource.All))]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task TablesAreCopied(string source) => DesignSource.OpenAsync(source, static async (session, schema) =>
    {
        var design = DesignSource.Start(session, schema, Table);
        var code = DesignSource.Add(design, "code");
        var text = TypeSuggestion.For(string.Empty, session.Dialect.Types);
        design.Edit(null, table => DesignEdits.Set(table, code, table.Columns[code] with { Type = text is "text" ? text : "VARCHAR(40)", Required = true }));
        design.Edit(null, table => DesignEdits.SetUnique(table, code, true));
        _ = DesignSource.Add(design, "amount");
        design.Edit(null, static table => table with { Checks = [new(null, "amount > 0")], Indexes = [new("visitors_amount_idx", false, ["amount"], null, null, null)] });
        _ = await DesignSource.RunAsync(session, design);
        var stored = await session.DescribeAsync(design.Current.Item, CancellationToken.None);
        var copy = new TableDesign(session.Dialect, null, NewTable.Like(session.Dialect, stored, stored.Item with { Name = Copy }));
        _ = await DesignSource.RunAsync(session, copy);
        var read = await session.DescribeAsync(copy.Current.Item, CancellationToken.None);
        await Assert.That((read.Columns.Count, read.Checks.Count, read.Indexes.Count)).IsEqualTo((stored.Columns.Count, stored.Checks.Count, stored.Indexes.Count));
        await Assert.That(DesignEdits.IsUnique(read, "code")).IsTrue();
        await Assert.That(DesignEdits.IsNumbered(read.Columns[0])).IsTrue();
    });

    /// <summary>Verifies that rows are copied into tables with new numbers, and that queries become tables.</summary>
    /// <param name="source">Source name.</param>
    /// <returns>Completion of the test.</returns>
    [Test]
    [MethodDataSource(typeof(DesignSource), nameof(DesignSource.All))]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task RowsAreCopied(string source) => DesignSource.OpenAsync(source, static async (session, schema) =>
    {
        var design = DesignSource.Start(session, schema, Table);
        _ = DesignSource.Add(design, Name);
        _ = await DesignSource.RunAsync(session, design);
        var relation = session.Dialect.Relation(design.Current.Item);
        for (var row = 0; row < Rows; row++)
        {
            _ = await session.ExecuteAsync($"INSERT INTO {relation} (name) VALUES ('row')", CancellationToken.None);
        }

        _ = await session.ExecuteAsync($"DELETE FROM {relation} WHERE id = 1", CancellationToken.None);
        var stored = await session.DescribeAsync(design.Current.Item, CancellationToken.None);
        var guests = NewTable.Like(session.Dialect, stored, stored.Item with { Name = Copy });
        guests = DesignEdits.Rename(guests, 1, "label", session.Dialect);
        List<DesignStep> steps = [.. DesignSteps.Write(session.Dialect, null, guests, []), RowCopy.Write(session.Dialect, stored, guests)!];
        await DesignRun.RunAsync(session, steps, null, CancellationToken.None);
        var copied = session.Dialect.Relation(guests.Item);
        await Assert.That(await DesignSource.ValueAsync(session, $"SELECT MAX(id) FROM {copied}")).IsEqualTo("1");
        foreach (var hasRows in (bool[])[true, false])
        {
            var item = stored.Item with { Name = hasRows ? "full_table" : "empty_table" };
            await DesignRun.RunAsync(session, QueryTable.Write(session.Dialect, item, $"SELECT label FROM {copied} WHERE id = 1;", hasRows), null, CancellationToken.None);
            await Assert.That(await DesignSource.ValueAsync(session, $"SELECT COUNT(label) FROM {session.Dialect.Relation(item)}")).IsEqualTo(hasRows ? "1" : "0");
        }
    });

    /// <summary>Verifies that rows are copied when columns have the names of keywords.</summary>
    /// <param name="source">Source name.</param>
    /// <returns>Completion of the test.</returns>
    [Test]
    [MethodDataSource(typeof(DesignSource), nameof(DesignSource.All))]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task KeywordsAreCopied(string source) => DesignSource.OpenAsync(source, static async (session, schema) =>
    {
        var design = DesignSource.Start(session, schema, Table);
        _ = DesignSource.Add(design, Keyword);
        _ = await DesignSource.RunAsync(session, design);
        var stored = await session.DescribeAsync(design.Current.Item, CancellationToken.None);
        _ = await session.ExecuteAsync($"INSERT INTO {session.Dialect.Relation(stored.Item)} ({session.Dialect.Declared(Keyword)}) VALUES ('row')", CancellationToken.None);
        var guests = NewTable.Like(session.Dialect, stored, stored.Item with { Name = Copy });
        await DesignRun.RunAsync(session, [.. DesignSteps.Write(session.Dialect, null, guests, []), RowCopy.Write(session.Dialect, stored, guests)!], null, CancellationToken.None);
        await Assert.That(await DesignSource.ValueAsync(session, $"SELECT {session.Dialect.Column(Keyword)} FROM {session.Dialect.Relation(guests.Item)}")).IsEqualTo("row");
    });

    /// <summary>Verifies the statement for SQL Server and the refused queries.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    public async Task QueriesAreChecked()
    {
        var item = new CatalogItem(CatalogKind.Table, "copy", "dbo");
        await Assert.That(QueryTable.Write(SqlDialects.SqlServer, item, "SELECT 1 AS a", false)[0].Sql).IsEqualTo("SELECT * INTO [dbo].[copy] FROM (\nSELECT 1 AS a\n) AS result WHERE 1 = 0");
        await Assert.That(QueryTable.Write(SqlDialects.SqlServer, item, "SELECT a FROM t ORDER BY a", true)[0].Sql).IsEqualTo("SELECT * INTO [dbo].[copy] FROM (\nSELECT a FROM t\n) AS result");
        await Assert.That(() => QueryTable.Write(SqlDialects.SqlServer, item, "WITH b AS (SELECT 1 AS a) SELECT a FROM b", true)).Throws<ArgumentException>();
        await Assert.That(() => QueryTable.Write(SqlDialects.Native, item, "DELETE FROM t", true)).Throws<ArgumentException>();
        await Assert.That(() => QueryTable.Write(SqlDialects.Native, item, "SELECT 1; SELECT 2", true)).Throws<ArgumentException>();
    }

    /// <summary>Verifies that a numbered key stays a number when its name changes, and stops numbering when it gets a type without numbers.</summary>
    /// <param name="engine">Engine.</param>
    /// <returns>Completion of the test.</returns>
    [Test]
    [MethodDataSource(typeof(DesignSource), nameof(DesignSource.All))]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task NumberedKeysCanBeCreated(string engine) => DesignSource.OpenAsync(engine, static async (session, schema) =>
    {
        foreach (var isText in (bool[])[false, true])
        {
            var design = DesignSource.Start(session, schema, $"books_{isText}");
            await Assert.That(design.Current.Columns[0].IsIdentity).IsTrue();
            foreach (var name in (string[])[string.Empty, "isbn"])
            {
                design.Edit(null, table => DesignEdits.Rename(table, 0, name, session.Dialect));
            }

            await Assert.That(DesignEdits.IsNumbered(design.Current.Columns[0])).IsTrue();
            if (isText)
            {
                design.Edit(null, static table => DesignEdits.SetType(table, 0, "VARCHAR(20)"));
            }

            _ = await DesignSource.RunAsync(session, design);
            var stored = await session.DescribeAsync(design.Current.Item, CancellationToken.None);
            await Assert.That(TypeMeaning.Shape(stored.Columns[0].Type).Family).IsEqualTo(isText ? TypeFamily.Text : TypeFamily.Integer);
            await Assert.That(DesignEdits.IsNumbered(stored.Columns[0])).IsEqualTo(!isText);
        }
    });

    /// <summary>Verifies that automatic numbers in a column without numbers are explained.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    public async Task NumbersNeedNumbers()
    {
        var table = new TableModel(new(CatalogKind.Table, Table), [new("size", "DATE", IsIdentity: true)], [], [], [], []);
        await Assert.That(() => DesignSteps.Write(SqlDialects.PostgreSql, null, table, []))
            .Throws<ArgumentException>()
            .WithMessage("size cannot count its rows with the type DATE. Choose a whole number type, or turn off the automatic numbers.");
    }

    /// <summary>Verifies that typed text cannot end its statement, and that text without quotes is explained.</summary>
    /// <param name="type">Type.</param>
    /// <param name="value">Default, or an empty text.</param>
    /// <param name="condition">Condition, or an empty text.</param>
    /// <param name="problem">Start of the expected message, or an empty text.</param>
    /// <returns>Completion of the test.</returns>
    [Test]
    [Arguments("INTEGER", "1); DROP TABLE visitors; --", "", "Check the default of size:")]
    [Arguments("INTEGER, other INTEGER", "", "", "Check the type of size:")]
    [Arguments("INTEGER) --", "", "", "Check the type of size:")]
    [Arguments("VARCHAR(20)", "'it", "", "Check the default of size:")]
    [Arguments("VARCHAR(20)", "not yet", "", "The default of size is a text, which needs single quotes: 'not yet'.")]
    [Arguments("VARCHAR(20)", "open", "", "The default of size is a text, which needs single quotes: 'open'.")]
    [Arguments("INTEGER", "", "size > 1 -- small", "Check the condition:")]
    [Arguments("INTEGER", "", "size > (1", "Check the condition:")]
    [Arguments("DECIMAL(10, 2)", "(1 + 2) * 3", "size IN (1, 2) /* few */", "")]
    [Arguments("VARCHAR(20)", "'a; b (c'", "size <> ';)'", "")]
    [Arguments("VARCHAR(20)", "current_user", "", "")]
    [Arguments("VARCHAR(20)", "12", "", "")]
    public async Task TypedTextIsChecked(string type, string value, string condition, string problem)
    {
        var column = new ColumnModel("size", type, Default: value.Length == 0 ? null : value);
        var table = new TableModel(new(CatalogKind.Table, Table), [column], [], [], condition.Length == 0 ? [] : [new(null, condition)], []);
        var message = string.Empty;
        try
        {
            _ = DesignSteps.Write(SqlDialects.PostgreSql, null, table, []);
        }
        catch (ArgumentException error)
        {
            message = error.Message;
        }

        await Assert.That(message).StartsWith(problem);
        await Assert.That(message.Length == 0).IsEqualTo(problem.Length == 0);

        // Whatever is stored already is written as it is.
        var stored = table with { Columns = [column with { Original = column.Name }] };
        await Assert.That(DesignSteps.Write(SqlDialects.PostgreSql, stored, stored, [])).IsEmpty();
    }

    /// <summary>Verifies that descriptions and triggers are stored where the source has them.</summary>
    /// <param name="source">Source name.</param>
    /// <returns>Completion of the test.</returns>
    [Test]
    [MethodDataSource(typeof(DesignSource), nameof(DesignSource.All))]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task DescriptionsAreStored(string source) => DesignSource.OpenAsync(source, static async (session, schema) =>
    {
        if ((session.Dialect.Features & DialectFeatures.Comments) == 0)
        {
            return;
        }

        const string note = "It's 100\\% new";
        var design = DesignSource.Start(session, schema, Table);
        design.Edit(null, static table => DesignEdits.Set(table, 0, table.Columns[0] with { Comment = note }) with { Comment = "People" });
        _ = await DesignSource.RunAsync(session, design);
        var stored = await session.DescribeAsync(design.Current.Item, CancellationToken.None);
        await Assert.That((stored.Comment, stored.Columns[0].Comment)).IsEqualTo(("People", note));
        var change = new TableDesign(session.Dialect, stored, stored);
        change.Edit(null, table => DesignEdits.Rename(DesignEdits.Set(table, 0, table.Columns[0] with { Comment = "Number" }), 0, "key", change.Dialect) with { Comment = null });
        _ = await DesignSource.RunAsync(session, change);
        var changed = await session.DescribeAsync(stored.Item, CancellationToken.None);
        await Assert.That((changed.Comment, changed.Columns[0].Name, changed.Columns[0].Comment)).IsEqualTo((null, "key", "Number"));
        await Assert.That(DesignEdits.IsNumbered(changed.Columns[0])).IsTrue();
        await Assert.That(DesignSteps.Write(session.Dialect, changed, changed, [])).IsEmpty();
        change.Load(changed);
        change.Edit(null, static table => DesignEdits.Set(table, 0, table.Columns[0] with { Comment = null }));
        _ = await DesignSource.RunAsync(session, change);
        await Assert.That((await session.DescribeAsync(stored.Item, CancellationToken.None)).Columns[0].Comment).IsNull();
    });

    /// <summary>Verifies that the columns of an index keep their order when the index is created again or its table is used as an example, until the order is removed.</summary>
    /// <param name="adapter">Adapter name.</param>
    /// <returns>Completion of the test.</returns>
    [Test]
    [MethodDataSource(typeof(Servers), nameof(Servers.All))]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task IndexesKeepTheirOrder(string adapter) => DesignSource.OpenAsync(adapter, static async (session, schema) =>
    {
        const string label = "the label";
        var relation = session.Dialect.Relation(new(CatalogKind.Table, Table, schema));
        _ = await session.ExecuteAsync($"CREATE TABLE {relation} (id INTEGER, name VARCHAR(20), size INTEGER)", CancellationToken.None);
        _ = await session.ExecuteAsync($"CREATE INDEX by_name ON {(session.Dialect == SqlDialects.Sqlite ? Table : relation)} (name DESC, id)", CancellationToken.None);
        var item = new CatalogItem(CatalogKind.Table, Table, schema);
        var stored = await session.DescribeAsync(item, CancellationToken.None);
        await Assert.That(DesignSteps.Write(session.Dialect, stored, stored, [])).IsEmpty();

        var change = new TableDesign(session.Dialect, stored, stored);
        change.Edit(null, table => DesignEdits.Rename(table, 1, label, change.Dialect));
        change.Edit(null, static table => table with { Indexes = [table.Indexes[0] with { Parts = [.. table.Indexes[0].Parts, "size"] }] });
        _ = await DesignSource.RunAsync(session, change);
        var changed = await session.DescribeAsync(item, CancellationToken.None);
        await Assert.That(string.Join('|', IndexOrder.Read(changed.Indexes[0]))).IsEqualTo($"{label} DESC|id|size");

        var copy = NewTable.Like(session.Dialect, changed, item with { Name = Copy });
        await DesignRun.RunAsync(session, DesignSteps.Write(session.Dialect, null, copy, []), null, CancellationToken.None);
        copy = await session.DescribeAsync(copy.Item, CancellationToken.None);
        await Assert.That(string.Join('|', IndexOrder.Read(copy.Indexes[0]))).IsEqualTo($"{label} DESC|id|size");

        change.Load(changed);
        change.Edit(null, static table => table with { Indexes = [table.Indexes[0] with { Parts = IndexOrder.Change(table.Indexes[0], table.Indexes[0].Parts) }] });
        _ = await DesignSource.RunAsync(session, change);
        changed = await session.DescribeAsync(item, CancellationToken.None);
        await Assert.That(string.Join('|', IndexOrder.Read(changed.Indexes[0]))).IsEqualTo($"{label}|id|size");
    });

    /// <summary>Verifies that a failed script leaves the connection usable and changes nothing where the source can undo it.</summary>
    /// <param name="source">Source name.</param>
    /// <returns>Completion of the test.</returns>
    [Test]
    [MethodDataSource(typeof(DesignSource), nameof(DesignSource.All))]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task FailuresLeaveTheConnectionUsable(string source) => DesignSource.OpenAsync(source, static async (session, schema) =>
    {
        var design = DesignSource.Start(session, schema, Table);
        _ = await DesignSource.RunAsync(session, design);
        IReadOnlyList<DesignStep> steps =
        [
            .. session.Dialect.Create(new TableModel(design.Current.Item with { Name = "second" }, [new("id", "INTEGER", true)], [], [], [], [])),
            new("CREATE TABLE broken (", "Create a table that is not complete"),
        ];
        await Assert.That(async () => await DesignRun.RunAsync(session, steps, null, CancellationToken.None)).Throws<Exception>();
        var stored = await session.DescribeAsync(design.Current.Item, CancellationToken.None);
        await Assert.That(stored.Columns.Count).IsEqualTo(1);
        var isUndone = (session.Dialect.Features & DialectFeatures.TransactionalDesign) != 0;
        await Assert.That(await ExistsAsync(session, design.Current.Item with { Name = "second" })).IsEqualTo(!isUndone);
    });

    /// <summary>Verifies that triggers are created, replaced and removed with the table.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task TriggersFollowTheTable() => DesignSource.OpenAsync(Data.Servers.Sqlite, static async (session, schema) =>
    {
        var design = DesignSource.Start(session, schema, Table);
        _ = DesignSource.Add(design, "note");
        var trigger = new TriggerModel("stamp", "After insert", "CREATE TRIGGER stamp AFTER INSERT ON visitors BEGIN UPDATE visitors SET note = 'new' WHERE id = NEW.id; END");
        design.Edit(null, table => table with { Triggers = [trigger] });
        _ = await DesignSource.RunAsync(session, design);
        _ = await session.ExecuteAsync("INSERT INTO visitors (note) VALUES ('old')", CancellationToken.None);
        await Assert.That(await DesignSource.ValueAsync(session, "SELECT note FROM visitors")).IsEqualTo("new");
        var stored = await session.DescribeAsync(design.Current.Item, CancellationToken.None);
        await Assert.That(stored.Triggers.Count).IsEqualTo(1);
        var change = new TableDesign(session.Dialect, stored, stored);
        change.Edit(null, static table => DesignEdits.Set(table, 1, table.Columns[1] with { Required = true }));
        _ = await DesignSource.RunAsync(session, change);
        var changed = await session.DescribeAsync(stored.Item, CancellationToken.None);
        await Assert.That((changed.Triggers.Count, changed.Columns[1].Required)).IsEqualTo((1, true));
        change.Load(changed);
        change.Edit(null, static table => table with { Triggers = [] });
        _ = await DesignSource.RunAsync(session, change);
        await Assert.That((await session.DescribeAsync(stored.Item, CancellationToken.None)).Triggers).IsEmpty();
    });

    /// <summary>Reports whether a table exists.</summary>
    /// <param name="session">Source.</param>
    /// <param name="item">Table.</param>
    /// <returns>Whether it can be read.</returns>
    private static async Task<bool> ExistsAsync(IDataSession session, CatalogItem item)
    {
        try
        {
            _ = await DesignSource.ValueAsync(session, $"SELECT COUNT(*) FROM {session.Dialect.Relation(item)}");
            return true;
        }
        catch (Exception error) when (error is System.Data.Common.DbException or InvalidOperationException or KeyNotFoundException or FormatException)
        {
            return false;
        }
    }
}
