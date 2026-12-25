// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Guides;
using ReactiveDB.UI.Data.Native;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.Data.Transfer;
using ReactiveDB.UI.Features.Transfer;
using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Tests.Data.Transfer;

/// <summary>Checks copies with references, equal names, failures and dates at the limits.</summary>
public sealed class CopyRulesTests
{
    /// <summary>Rows of the table that refers to itself.</summary>
    private const int People = 3;

    /// <summary>Tables with the same name.</summary>
    private const int Tables = 2;

    /// <summary>Table that two databases of a server have.</summary>
    private const string Words = "words";

    /// <summary>Creates that table.</summary>
    private const string CreateWords = "CREATE TABLE words (id INTEGER PRIMARY KEY)";

    /// <summary>Table of a database that is attached or cannot be changed.</summary>
    private const string Books = "books";

    /// <summary>Name of an attached database.</summary>
    private const string Shelf = "shelf";

    /// <summary>Rows can refer to later rows of the same table.</summary>
    /// <param name="adapter">Destination.</param>
    /// <returns>Completion of the test.</returns>
    [Test]
    [Arguments("")]
    [Arguments(Servers.Sqlite)]
    [Arguments(Servers.PostgreSql)]
    [Arguments(Servers.MySql)]
    [Arguments(Servers.SqlServer)]
    public async Task ReferencesToLaterRowsAreKept(string adapter)
    {
        await using var scope = adapter.Length == 0 ? null : await Servers.TryOpenAsync(adapter);
        if (scope is null && adapter.Length != 0)
        {
            return;
        }

        await using var source = SourceFactory.CreateMemory(1);
        await using var memory = SourceFactory.CreateMemory(1);
        var target = scope?.Session ?? (IDataSession)memory;
        const string rows = "INSERT INTO people VALUES (9, NULL); INSERT INTO people VALUES (1, 9), (2, 1)";
        _ = await source.ExecuteAsync($"CREATE TABLE people (id INTEGER PRIMARY KEY, boss INTEGER REFERENCES people(id)); {rows}", CancellationToken.None);
        var result = await RunAsync(new(source, await ItemsAsync(source, null), target, scope?.Schema, ExistingTables.Stop, true, false));
        await Assert.That(result.Rows).IsEqualTo(People);
        await Assert.That(result.Notes).IsEmpty();
        var copy = await target.DescribeAsync(new(CatalogKind.Table, "people", scope?.Schema), CancellationToken.None);
        await Assert.That(copy.ForeignKeys[0].Target.Name).IsEqualTo("people");
    }

    /// <summary>Tables of two schemas with the same name become two tables.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    public async Task EqualNamesAreNumbered()
    {
        await using var source = SourceFactory.CreateMemory(1);
        await using var target = SourceFactory.CreateMemory(1);
        const string script = "CREATE SCHEMA north; CREATE SCHEMA south; CREATE TABLE north.sales (id INTEGER); CREATE TABLE south.sales (id INTEGER); "
            + "INSERT INTO north.sales VALUES (1); INSERT INTO south.sales VALUES (2)";
        _ = await source.ExecuteAsync(script, CancellationToken.None);
        var items = new CatalogItem[] { new(CatalogKind.Table, "sales", "north"), new(CatalogKind.Table, "sales", "south") };
        var result = await RunAsync(new(source, items, target, null, ExistingTables.Stop, true, false));
        await Assert.That(result.Tables).IsEqualTo(Tables);
        await Assert.That(result.Notes[0]).IsEqualTo("south.sales: the copy is called sales_2, because another copied table has this name.");
        await Assert.That(await SessionReader.TextAsync(target, "SELECT id FROM sales UNION ALL SELECT id FROM sales_2")).IsEqualTo("1;2");
    }

    /// <summary>Indexes receive another name when a different table already uses theirs, as every table of a MySQL database can.</summary>
    /// <param name="adapter">Source.</param>
    /// <returns>Completion of the test.</returns>
    [Test]
    [Arguments("")]
    [Arguments(Servers.MySql)]
    [Arguments(Servers.SqlServer)]
    public async Task IndexNamesStayDifferent(string adapter)
    {
        await using var scope = adapter.Length == 0 ? null : await Servers.TryOpenAsync(adapter);
        if (scope is null && adapter.Length != 0)
        {
            return;
        }

        using var directory = new TemporaryDirectory();
        await using var memory = SourceFactory.CreateMemory(1);
        await using var target = SourceFactory.CreateMemory(1);
        var source = scope?.Session ?? (IDataSession)memory;
        _ = await source.ExecuteAsync("CREATE TABLE a (id INTEGER PRIMARY KEY, shop INTEGER); CREATE INDEX shop ON a (shop)", CancellationToken.None);
        if (scope is not null)
        {
            _ = await source.ExecuteAsync("CREATE TABLE b (id INTEGER PRIMARY KEY, shop INTEGER); CREATE INDEX shop ON b (shop)", CancellationToken.None);
        }

        _ = await target.ExecuteAsync("CREATE TABLE c (shop INTEGER); CREATE INDEX shop ON c (shop)", CancellationToken.None);
        var items = await ItemsAsync(source, scope?.Schema);
        _ = await RunAsync(new(source, items, target, null, ExistingTables.Stop, true, false));
        await Assert.That((await target.DescribeAsync(new(CatalogKind.Table, "a"), CancellationToken.None)).Indexes[0].Name).IsEqualTo("a_shop");

        var tables = Array.ConvertAll(items, item => (Func<CancellationToken, Task<TransferRows>>)(token => TransferSource.FromRelationAsync(source, item, token)));
        var file = new ExportFile(directory.File("all.sql"), tables);
        _ = await ExportRun.SaveAsync(ExportFormat.ForPath(file.Path)!, ExportOptions.Default with { HasDefinition = true }, [file], false, new Progress<WorkProgress>(), CancellationToken.None);
        await using var empty = SourceFactory.CreateMemory(1);
        _ = await empty.ExecuteAsync(await File.ReadAllTextAsync(file.Path), CancellationToken.None);
        await Assert.That((await empty.DescribeAsync(new(CatalogKind.Table, "a"), CancellationToken.None)).Indexes[0].Name).IsEqualTo("shop");
    }

    /// <summary>A copied table numbers new rows after the copied ones, and keeps plain default values.</summary>
    /// <param name="from">Source.</param>
    /// <param name="to">Destination.</param>
    /// <returns>Completion of the test.</returns>
    [Test]
    [MatrixDataSource]
    public async Task NewRowsAreNumbered(
        [Matrix("", Servers.Sqlite, Servers.PostgreSql, Servers.MySql, Servers.SqlServer)] string from,
        [Matrix("", Servers.Sqlite, Servers.PostgreSql, Servers.MySql, Servers.SqlServer)] string to)
    {
        var (first, source, schema) = await OpenAsync(from);
        await using var closingSource = first;
        var (second, target, destination) = await OpenAsync(to);
        await using var closingTarget = second;
        if (source is null || target is null)
        {
            return;
        }

        var definition = from switch
        {
            "" => "CREATE SEQUENCE ids START 1; CREATE TABLE parts (name VARCHAR(20), id BIGINT PRIMARY KEY DEFAULT nextval('ids')",
            Servers.Sqlite => "CREATE TABLE parts (name VARCHAR(20), id INTEGER PRIMARY KEY AUTOINCREMENT",
            Servers.PostgreSql => "CREATE TABLE parts (name VARCHAR(20), id serial PRIMARY KEY",
            Servers.SqlServer => "CREATE TABLE parts (name VARCHAR(20), id int IDENTITY PRIMARY KEY",
            _ => "CREATE TABLE parts (name VARCHAR(20), id int AUTO_INCREMENT PRIMARY KEY",
        };
        _ = await source.ExecuteAsync($"{definition}, amount INTEGER DEFAULT 5)", CancellationToken.None);
        _ = await source.ExecuteAsync("INSERT INTO parts (name) VALUES ('a'), ('b')", CancellationToken.None);
        var result = await RunAsync(new(source, await ItemsAsync(source, schema), target, destination, ExistingTables.Stop, true, false));
        await Assert.That(result.Notes).IsEmpty();
        _ = await target.ExecuteAsync("INSERT INTO parts (name) VALUES ('c')", CancellationToken.None);
        await Assert.That(await SessionReader.TextAsync(target, "SELECT * FROM parts ORDER BY id")).IsEqualTo("a|1|5;b|2|5;c|3|5");
    }

    /// <summary>Rows with their own numbers do not hide the numbers that a table gives to later rows.</summary>
    /// <param name="adapter">Destination.</param>
    /// <param name="type">Type of the key.</param>
    /// <returns>Completion of the test.</returns>
    [Test]
    [Arguments(Servers.PostgreSql, "serial")]
    [Arguments(Servers.MySql, "int AUTO_INCREMENT")]
    [Arguments(Servers.SqlServer, "int IDENTITY")]
    public async Task ImportedNumbersAreSkipped(string adapter, string type)
    {
        if (await Servers.TryOpenAsync(adapter) is not { } scope)
        {
            return;
        }

        await using var closing = scope;
        using var directory = new TemporaryDirectory();
        _ = await scope.Session.ExecuteAsync($"CREATE TABLE parts (id {type} PRIMARY KEY, name text)", CancellationToken.None);
        var rows = await ImportFiles.ReadAsync(directory, "parts.csv", "id,name\n1,a\n2,b\n");
        _ = await ImportFiles.RunAsync(await ImportFiles.PlanAsync(rows, scope.Session, new(CatalogKind.Table, "parts", scope.Schema), ImportMode.Add));
        _ = await scope.Session.ExecuteAsync("INSERT INTO parts (name) VALUES ('c')", CancellationToken.None);
        await Assert.That(await SessionReader.TextAsync(scope.Session, "SELECT * FROM parts ORDER BY id")).IsEqualTo("1|a;2|b;3|c");
    }

    /// <summary>Only plain defaults that fit the new column are kept.</summary>
    /// <param name="value">Default of the source.</param>
    /// <param name="type">New type.</param>
    /// <param name="expected">Kept default, or an empty string.</param>
    /// <returns>Completion of the test.</returns>
    [Test]
    [Arguments("0", "INTEGER", "0")]
    [Arguments("-1.50", "DECIMAL(10,2)", "-1.50")]
    [Arguments("1e3", "DOUBLE", "")]
    [Arguments("1", "BOOLEAN", "")]
    [Arguments("0", "VARCHAR", "")]
    [Arguments("'it''s'::text", "VARCHAR", "'it''s'")]
    [Arguments("'a\\'", "VARCHAR", "")]
    [Arguments("lower('A'::text)", "VARCHAR", "")]
    [Arguments("CURRENT_TIMESTAMP", "TIMESTAMP", "")]
    [Arguments("((5))", "INTEGER", "5")]
    [Arguments("((-1.50))", "DECIMAL(10,2)", "-1.50")]
    [Arguments("(N'it''s')", "VARCHAR", "'it''s'")]
    [Arguments("(getdate())", "TIMESTAMP", "")]
    public async Task PlainDefaultsAreKept(string value, string type, string expected) => await Assert.That(ColumnDefaults.Portable(value, type, null) ?? string.Empty).IsEqualTo(expected);

    /// <summary>The digits before the separator survive when a type has more digits than the destination.</summary>
    /// <param name="precision">Digits of the source.</param>
    /// <param name="scale">Decimals of the source.</param>
    /// <param name="type">Expected type.</param>
    /// <returns>Completion of the test.</returns>
    [Test]
    [Arguments(65, 30, "DECIMAL(38,18)")]
    [Arguments(40, 2, "DECIMAL(38,2)")]
    [Arguments(40, 30, "DECIMAL(38,28)")]
    [Arguments(38, 38, "DECIMAL(38,38)")]
    [Arguments(10, 2, "DECIMAL(10,2)")]
    public async Task WideNumbersKeepTheirWholeDigits(int precision, int scale, string type)
    {
        var format = StoredFormats.Number(precision, scale);
        await Assert.That(TypeMap.For(format, null, false)).IsEqualTo(type);
        await Assert.That(TypeMap.For(format, ProviderDialect.SqlServer, false)).IsEqualTo(type.ToLowerInvariant());
    }

    /// <summary>A failure names the table at fault and the existing tables that keep new rows.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    public async Task FailureTellsWhatRemains()
    {
        await using var source = SourceFactory.CreateMemory(1);
        await using var target = SourceFactory.CreateMemory(1);
        _ = await source.ExecuteAsync("CREATE TABLE a (x INTEGER); INSERT INTO a VALUES (1); CREATE TABLE b (x VARCHAR); INSERT INTO b VALUES ('no number')", CancellationToken.None);
        _ = await target.ExecuteAsync("CREATE TABLE a (x INTEGER); CREATE TABLE b (x INTEGER)", CancellationToken.None);
        var refused = await Assert.That(async () => await RunAsync(new(source, await ItemsAsync(source, null), target, null, ExistingTables.Add, true, false))).Throws<InputException>();
        await Assert.That(refused!.Message).StartsWith("b: Row 1, column 'x', value \"no number\":");
        await Assert.That(refused.Message).DoesNotContain("Nothing was imported");
        await Assert.That(refused.Message).EndsWith("Rows were already stored in a.");
    }

    /// <summary>The last and first day of the calendar stay ordinary dates in PostgreSQL, in a script, in a copy and as a parameter.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    public async Task FirstAndLastDatesStayDates()
    {
        if (await Servers.TryOpenAsync(Servers.PostgreSql) is not { } scope)
        {
            return;
        }

        await using var closing = scope;
        using var directory = new TemporaryDirectory();
        await using var source = SourceFactory.CreateMemory(1);
        _ = await source.ExecuteAsync("CREATE TABLE terms (a DATE, b DATE, c TIMESTAMP)", CancellationToken.None);
        _ = await source.ExecuteAsync("INSERT INTO terms VALUES (DATE '0001-01-01', DATE '9999-12-31', TIMESTAMP '0001-01-01 00:00:00')", CancellationToken.None);
        var item = new CatalogItem(CatalogKind.Table, "terms");
        var file = new ExportFile(directory.File("terms.sql"), [token => TransferSource.FromRelationAsync(source, item, token)]);
        var options = ExportOptions.Default with { HasDefinition = true, Provider = scope.Dialect };
        _ = await ExportRun.SaveAsync(ExportFormat.ForPath(file.Path)!, options, [file], false, new Progress<WorkProgress>(), CancellationToken.None);
        _ = await scope.Session.ExecuteAsync(await File.ReadAllTextAsync(file.Path), CancellationToken.None);
        const string expected = "0001-01-01|9999-12-31|0001-01-01 00:00:00";
        await Assert.That(await SessionReader.TextAsync(scope.Session, "SELECT a::text, b::text, c::text FROM terms")).IsEqualTo(expected);
        await using var channel = scope.Session.OpenChannel();
        var values = new Dictionary<string, object?>(StringComparer.Ordinal) { ["a"] = DateOnly.MinValue, ["b"] = DateOnly.MaxValue, ["c"] = DateTime.MinValue };
        await foreach (var statement in channel.ExecuteAsync("SELECT (@a::date)::text, (@b::date)::text, (@c::timestamp)::text", new(0, values), CancellationToken.None))
        {
            await Assert.That(await SessionReader.TextAsync(statement.Rows!.Rows)).IsEqualTo(expected);
        }
    }

    /// <summary>Text of every language survives on a MySQL server whose databases start with an old encoding.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    public async Task OldEncodingsKeepText()
    {
        if (await Servers.TryOpenAsync(Servers.MySql) is not { } scope)
        {
            return;
        }

        await using var closing = scope;
        await using var source = SourceFactory.CreateMemory(1);
        _ = await scope.Session.ExecuteAsync($"ALTER DATABASE {scope.Schema} CHARACTER SET latin1", CancellationToken.None);
        _ = await source.ExecuteAsync("CREATE TABLE words (id INTEGER PRIMARY KEY, word VARCHAR); INSERT INTO words VALUES (1, '姓名 😀')", CancellationToken.None);
        _ = await RunAsync(new(source, await ItemsAsync(source, null), scope.Session, scope.Schema, ExistingTables.Stop, true, false));
        await Assert.That(await SessionReader.TextAsync(scope.Session, "SELECT word FROM words")).IsEqualTo("姓名 😀");
    }

    /// <summary>Only the tables of its own database are chosen when a MySQL source is copied, although the source shows every database of the server.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    public async Task OtherDatabasesAreNotChosen()
    {
        if (await Servers.TryOpenAsync(Servers.MySql) is not { } scope)
        {
            return;
        }

        await using var closing = scope;
        await using var other = await Servers.OpenAsync(Servers.MySql);
        _ = await scope.Session.ExecuteAsync(CreateWords, CancellationToken.None);
        _ = await other.Session.ExecuteAsync(CreateWords, CancellationToken.None);
        var relations = new Dictionary<string, CatalogItem>(StringComparer.Ordinal);
        var choices = await ExportDialog.RelationsAsync(scope.Session, null, relations, CancellationToken.None);
        await Assert.That(string.Join(',', Array.ConvertAll(Array.FindAll([.. choices], static choice => choice.IsChecked), static choice => choice.Text))).IsEqualTo(Words);
        await Assert.That(relations[Words].Schema).IsEqualTo(scope.Schema);
        await Assert.That(choices[0].Text).IsEqualTo(Words);
        await Assert.That(Array.Exists([.. relations.Values], item => item.Schema == other.Schema)).IsTrue();
    }

    /// <summary>The name that the user gave a connection does not hide which of the databases of the server is its own.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    public async Task NamedConnectionsKnowTheirDatabase()
    {
        if (await Servers.TryOpenAsync(Servers.MySql) is not { } scope)
        {
            return;
        }

        await using var closing = scope;
        await using var named = await scope.AnotherAsync(scope.Details with { Label = "Work" });
        _ = await named.ExecuteAsync($"{CreateWords}; INSERT INTO words VALUES (1)", CancellationToken.None);
        var relations = new Dictionary<string, CatalogItem>(StringComparer.Ordinal);
        var choices = await ExportDialog.RelationsAsync(named, null, relations, CancellationToken.None);
        await Assert.That(choices[0] is { Text: Words, IsChecked: true }).IsTrue();
        await Assert.That(GuideTables.IsHome(named, relations[Words])).IsTrue();

        await using var source = SourceFactory.CreateMemory(1);
        _ = await source.ExecuteAsync(CreateWords, CancellationToken.None);
        var plan = new CopyPlan(source, await ItemsAsync(source, null), named, null, ExistingTables.Stop, true, false);
        await Assert.That(await CopyRun.FindExistingAsync(plan, CancellationToken.None)).IsEquivalentTo([Words]);
        var itself = plan with { Source = scope.Session, Items = [relations[Words]], Existing = ExistingTables.Replace };
        await Assert.That(() => CopyRun.CheckAsync(itself, CancellationToken.None)).Throws<InputException>().WithMessageContaining("onto itself");
    }

    /// <summary>A database that is open for reading only offers its tables, also when it is attached.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    public async Task ReadOnlyDatabasesAreListed()
    {
        using var directory = new TemporaryDirectory();
        var path = directory.File("shelf.dbrx");
        await using (var session = await SourceFactory.OpenDatabaseAsync(path, new NativeOpenOptions { Create = true }, CancellationToken.None))
        {
            _ = await session.ExecuteAsync("CREATE TABLE books (id INTEGER PRIMARY KEY); INSERT INTO books VALUES (1)", CancellationToken.None);
        }

        await using var reading = await SourceFactory.OpenDatabaseAsync(path, new NativeOpenOptions { IsReadOnly = true }, CancellationToken.None);
        var relations = new Dictionary<string, CatalogItem>(StringComparer.Ordinal);
        var choices = await ExportDialog.RelationsAsync(reading, null, relations, CancellationToken.None);
        await Assert.That(choices.Count).IsEqualTo(1);
        await Assert.That(choices[0].Text).IsEqualTo(Books);

        await using var target = SourceFactory.CreateMemory(1);
        var result = await RunAsync(new(reading, [relations[Books]], target, null, ExistingTables.Stop, true, false));
        await Assert.That(result.Rows).IsEqualTo(1);

        _ = await target.Attachments.AttachAsync(Shelf, reading.Store, true, CancellationToken.None);
        _ = await ExportDialog.RelationsAsync(target, null, relations, CancellationToken.None);
        await Assert.That(Array.Exists([.. relations.Values], static item => item is { Name: Books, Database: Shelf })).IsTrue();
    }

    /// <summary>A table of an attached database does not take the name of a table in the database itself, and is not emptied instead of it.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    public async Task AttachedTablesAreOtherTables()
    {
        await using var source = SourceFactory.CreateMemory(1);
        await using var target = SourceFactory.CreateMemory(1);
        await using var other = SourceFactory.CreateMemory(1);
        _ = await source.ExecuteAsync("CREATE TABLE books (id INTEGER PRIMARY KEY); INSERT INTO books VALUES (1), (2)", CancellationToken.None);
        _ = await other.ExecuteAsync("CREATE TABLE books (id INTEGER PRIMARY KEY); INSERT INTO books VALUES (7)", CancellationToken.None);
        _ = await target.Attachments.AttachAsync(Shelf, other.Store, false, CancellationToken.None);
        var items = await ItemsAsync(source, null);

        _ = await RunAsync(new(source, items, target, null, ExistingTables.Replace, true, false));
        await Assert.That(await SessionReader.TextAsync(target, "SELECT count(*) FROM main.books")).IsEqualTo("2");
        await Assert.That(await SessionReader.TextAsync(other, "SELECT count(*) FROM books")).IsEqualTo("1");

        // The attached database is chosen like a schema.
        var there = new CopyPlan(source, items, target, Shelf, ExistingTables.Stop, true, false);
        await Assert.That(await CopyRun.FindExistingAsync(there, CancellationToken.None)).IsEquivalentTo([Books]);
        _ = await RunAsync(there with { Existing = ExistingTables.Replace });
        await Assert.That(await SessionReader.TextAsync(other, "SELECT count(*) FROM books")).IsEqualTo("2");
    }

    /// <summary>A workbook stores the last second of its calendar as text instead of refusing the whole table.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    public async Task WorkbookAcceptsTheLastSecond()
    {
        const int last = 2;
        using var directory = new TemporaryDirectory();
        await using var source = SourceFactory.CreateMemory(1);
        _ = await source.ExecuteAsync("CREATE TABLE terms (a TIMESTAMP, b TIMESTAMP, c TIME, d TIME)", CancellationToken.None);
        _ = await source.ExecuteAsync(
            "INSERT INTO terms VALUES (TIMESTAMP '9999-12-31 23:59:59', TIMESTAMP '9999-12-31 00:00:00', TIME '23:59:59.999999', TIME '23:59:59.999')",
            CancellationToken.None);
        var file = new ExportFile(directory.File("terms.xlsx"), [token => TransferSource.FromRelationAsync(source, new(CatalogKind.Table, "terms"), token)]);
        _ = await ExportRun.SaveAsync(ExportFormat.ForPath(file.Path)!, ExportOptions.Default, [file], false, new Progress<WorkProgress>(), CancellationToken.None);
        await using var files = await ImportSource.OpenAsync([file.Path], CancellationToken.None);
        var rows = await files.Items[0].OpenAsync(new(), CancellationToken.None);
        await Assert.That(rows.Sample[0].Values[0]).IsEqualTo("9999-12-31 23:59:59");
        await Assert.That(rows.Sample[0].Values[1]).IsTypeOf<DateTime>();
        await Assert.That(rows.Sample[0].Values[last]).IsEqualTo("23:59:59.999999");
        await Assert.That(rows.Sample[0].Values[last + 1]).IsNotNull();
    }

    /// <summary>Opens an empty database.</summary>
    /// <param name="adapter">Provider, or an empty text for ReactiveDB.</param>
    /// <returns>What must be closed, the session or null when the server is not available, and the schema.</returns>
    private static async Task<(IAsyncDisposable? Closing, IDataSession? Session, string? Schema)> OpenAsync(string adapter)
    {
        if (adapter.Length == 0)
        {
            var memory = SourceFactory.CreateMemory(1);
            return (memory, memory, null);
        }

        var scope = await Servers.TryOpenAsync(adapter);
        return (scope, scope?.Session, scope?.Schema);
    }

    /// <summary>Copies tables without a progress display.</summary>
    /// <param name="plan">Copy.</param>
    /// <returns>Outcome.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static Task<CopyResult> RunAsync(CopyPlan plan) => CopyRun.RunAsync(plan, new Progress<WorkProgress>(), CancellationToken.None);

    /// <summary>Lists tables.</summary>
    /// <param name="session">Source.</param>
    /// <param name="schema">Schema, or null.</param>
    /// <returns>Tables.</returns>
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
