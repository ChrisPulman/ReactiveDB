// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.Data.Transfer;
using ReactiveDB.UI.State;
using ReactiveDB.UI.Tests.Data.Files;

namespace ReactiveDB.UI.Tests.Data.Transfer;

/// <summary>Checks that files are read, converted and stored.</summary>
public sealed class ImportTests
{
    /// <summary>Destination table.</summary>
    private const string Items = "items";

    /// <summary>Files in the folder.</summary>
    private const int Files = 3;

    /// <summary>Good and damaged rows in a file.</summary>
    private const int FileRows = 2;

    /// <summary>Reads the stored rows in order.</summary>
    private const string Stored = "SELECT id, name, price FROM items ORDER BY id";

    /// <summary>File with values of every common type.</summary>
    private const string Typed = """
        id,Code,Amount,Rate,Day,Moment,Instant,Hour,Active,Mixed,Empty
        1,007,1.50,12345678901234567.125,2026-01-31,2026-01-31 14:30:00,2026-01-31T14:30:00Z,14:30,true,1,
        2,008,-2,0.5,2025-12-01,2025-12-01,2025-12-01T00:00:00+02:00,00:00:01,false,x,
        """;

    /// <summary>File with two rows that do not fit.</summary>
    private const string Damaged = "id;name;price\n1;one;1,5\n2;two;abc\n3;three\n4;\"four;4\";4\n";

    /// <summary>Guesses types without changing any value.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    public async Task TypesAreGuessed()
    {
        using var directory = new TemporaryDirectory();
        var rows = await ReadAsync(directory, "typed.csv", Typed);
        var columns = ImportMapping.ForNew(rows, CultureInfo.InvariantCulture, null);
        var types = string.Join('|', Array.ConvertAll(columns, static column => column.Type));
        await Assert.That(types).IsEqualTo("INTEGER|VARCHAR|DOUBLE|DECIMAL(38,10)|DATE|TIMESTAMP|TIMESTAMPTZ|TIME|BOOLEAN|VARCHAR|VARCHAR");
        await Assert.That(columns[0].IsKey).IsTrue();
    }

    /// <summary>Recognizes how a file writes dates and decimal numbers.</summary>
    /// <param name="line">Values of the only row.</param>
    /// <param name="example">Recognized way.</param>
    /// <returns>Completion of the test.</returns>
    [Test]
    [Arguments("2026-01-31;1.5", "2026-01-31 and 1234.5")]
    [Arguments("31.01.2026;1,5", "31.01.2026 and 1234,5")]
    [Arguments("01/31/2026;1.5", "01/31/2026 and 1234.5")]
    [Arguments("31/01/2026;1,5", "31/01/2026 and 1234,5")]
    public async Task CultureIsRecognized(string line, string example)
    {
        using var directory = new TemporaryDirectory();
        var rows = await ReadAsync(directory, "local.csv", $"day;amount\n{line}\n");
        var culture = ImportCulture.Detect(rows);
        await Assert.That(culture.Name).IsEqualTo(example);
        await Assert.That(rows.Formats(culture.Culture)[0].Kind.ToString()).IsEqualTo("Date");
    }

    /// <summary>Stops at the first damaged row, or leaves damaged rows out and lists them.</summary>
    /// <param name="adapter">Destination.</param>
    /// <returns>Completion of the test.</returns>
    [Test]
    [Arguments("")]
    [Arguments(Servers.Sqlite)]
    [Arguments(Servers.PostgreSql)]
    [Arguments(Servers.MySql)]
    [Arguments(Servers.SqlServer)]
    public async Task DamagedRowsAreListed(string adapter)
    {
        if (await OpenAsync(adapter) is not { } scope)
        {
            return;
        }

        await using var closing = scope.Owner;
        using var directory = new TemporaryDirectory();
        var rows = await ReadAsync(directory, "damaged.csv", Damaged);
        var culture = ImportCulture.All[^1].Culture;
        var plan = new ImportPlan(rows, Columns(rows, scope.Session, "DOUBLE"), scope.Session, scope.Item, ImportMode.Create, culture);
        var refused = await Assert.That(() => RunAsync(plan)).Throws<InputException>();
        await Assert.That(refused!.Message).StartsWith("Row 2, column 'price', value \"abc\":");
        var result = await RunAsync(plan with { SkipsErrors = true });
        await Assert.That(result.Rejected).IsEqualTo(FileRows);
        await Assert.That(result.Problems[1].Text).IsEqualTo("Row 3: The row has 2 fields instead of 3.");
        await Assert.That(result.Stored).IsEqualTo(FileRows);
        await Assert.That(await SessionReader.TextAsync(scope.Session, Sql(scope))).IsEqualTo("1|one|1.5;4|four;4|4");
    }

    /// <summary>Adds, updates, completes and replaces the rows of an existing table.</summary>
    /// <param name="adapter">Destination.</param>
    /// <returns>Completion of the test.</returns>
    [Test]
    [Arguments("")]
    [Arguments(Servers.Sqlite)]
    [Arguments(Servers.PostgreSql)]
    [Arguments(Servers.MySql)]
    [Arguments(Servers.SqlServer)]
    public async Task ModesTreatExistingRows(string adapter)
    {
        if (await OpenAsync(adapter) is not { } scope)
        {
            return;
        }

        await using var closing = scope.Owner;
        using var directory = new TemporaryDirectory();
        var first = await ReadAsync(directory, "first.csv", "id,name,price\n1,one,1\n2,two,2\n");
        _ = await RunAsync(new(first, Columns(first, scope.Session, "DOUBLE"), scope.Session, scope.Item, ImportMode.Create, CultureInfo.InvariantCulture));
        var second = await ReadAsync(directory, "second.csv", "PRICE,Id,name\n20,2,zwei\n30,3,drei\n");
        var table = await scope.Session.DescribeAsync(scope.Item, CancellationToken.None);
        var plan = new ImportPlan(second, ImportMapping.ForExisting(second, table), scope.Session, scope.Item, ImportMode.AddNew, CultureInfo.InvariantCulture) { Table = table };
        await Assert.That(plan.Key.Length).IsEqualTo(1);
        await Assert.That(() => RunAsync(plan with { Mode = ImportMode.Add })).ThrowsException();
        _ = await RunAsync(plan);
        await Assert.That(await SessionReader.TextAsync(scope.Session, Sql(scope))).IsEqualTo("1|one|1;2|two|2;3|drei|30");
        _ = await RunAsync(plan with { Mode = ImportMode.Update });
        await Assert.That(await SessionReader.TextAsync(scope.Session, Sql(scope))).IsEqualTo("1|one|1;2|zwei|20;3|drei|30");
        _ = await RunAsync(plan with { Mode = ImportMode.Replace });
        await Assert.That(await SessionReader.TextAsync(scope.Session, Sql(scope))).IsEqualTo("2|zwei|20;3|drei|30");
        if (scope.Session is not NativeSession native)
        {
            return;
        }

        _ = await native.Undo.UndoAsync(native.Undo.Entries.Value[0], CancellationToken.None);
        await Assert.That(await SessionReader.TextAsync(native, Sql(scope))).IsEqualTo("1|one|1;2|zwei|20;3|drei|30");
    }

    /// <summary>Dates in JSON are recognized, and exact numbers stay numbers in SQLite while it keeps their digits.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    public async Task JsonTypesAreRecognized()
    {
        using var directory = new TemporaryDirectory();
        var path = directory.File("sales.jsonl");
        await File.WriteAllTextAsync(
            path,
            """
            {"day":"2026-01-31","at":"2026-01-31T10:20:30","code":"2026-01","price":12.50,"long":12345678901234.56789}
            {"day":null,"at":"2026-02-01T00:00:00","code":"7","price":3,"long":1.5}
            """);
        await using var session = await SourceFactory.OpenSqliteAsync(directory.File("sales.db"), true, CancellationToken.None);
        await using var source = await ImportSource.OpenAsync([path], CancellationToken.None);
        var rows = await source.Items[0].OpenAsync(new(null), CancellationToken.None);
        await Assert.That(Types(ImportMapping.ForNew(rows, CultureInfo.InvariantCulture, null))).IsEqualTo("DATE TIMESTAMP VARCHAR DECIMAL(28,2) DECIMAL(28,5)");
        var columns = ImportMapping.ForNew(rows, CultureInfo.InvariantCulture, ProviderDialect.Sqlite);
        await Assert.That(Types(columns)).IsEqualTo("DATE TIMESTAMP TEXT DECIMAL(15,2) TEXT");
        _ = await RunAsync(new(rows, columns, session, new(CatalogKind.Table, "sales"), ImportMode.Create, CultureInfo.InvariantCulture));
        await Assert.That(await SessionReader.TextAsync(session, "SELECT day, at, code, typeof(price), sum(price) OVER (), long FROM sales"))
            .IsEqualTo("2026-01-31|2026-01-31 10:20:30|2026-01|real|15.5|12345678901234.56789;NULL|2026-02-01 00:00:00|7|integer|15.5|1.5");
    }

    /// <summary>Reads the files of a folder as one table with the columns of all.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    public async Task FilesAreCombined()
    {
        using var directory = new TemporaryDirectory();
        await File.WriteAllTextAsync(directory.File("a.csv"), "id,name\n1,one\n");
        await File.WriteAllTextAsync(directory.File("b.csv"), "price,id\n2.5,2\n");
        await File.WriteAllTextAsync(directory.File("c.json"), "[{\"id\": 3}]");
        await using var source = await ImportSource.OpenAsync([directory.Path], CancellationToken.None);
        await Assert.That(source.Items.Count).IsEqualTo(1 + Files);
        var rows = await source.Items[0].OpenAsync(new(source.Items[0].Text), CancellationToken.None);
        await using var session = SourceFactory.CreateMemory(1);
        var item = new CatalogItem(CatalogKind.Table, Items);
        var result = await RunAsync(new(rows, ImportMapping.ForNew(rows, CultureInfo.InvariantCulture, null), session, item, ImportMode.Create, CultureInfo.InvariantCulture));
        await Assert.That(result.Stored).IsEqualTo(FileRows);
        await Assert.That(await SessionReader.TextAsync(session, Stored)).IsEqualTo("1|one|NULL;2|NULL|2.5");
    }

    /// <summary>Offers the sheets of a workbook one by one before all together, and does not read the rows of a table twice.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    public async Task SheetsAreOfferedFirst()
    {
        using var directory = new TemporaryDirectory();
        await using var session = SourceFactory.CreateMemory(1);
        _ = await session.ExecuteAsync("CREATE TABLE people (id INTEGER); INSERT INTO people VALUES (1), (2);", CancellationToken.None);
        _ = await session.ExecuteAsync("CREATE TABLE towns (name VARCHAR); INSERT INTO towns VALUES ('Oslo');", CancellationToken.None);
        string[] names = ["people", "towns"];
        var tables = Array.ConvertAll(names, name => (Func<CancellationToken, Task<TransferRows>>)(token => TransferSource.FromRelationAsync(session, new(CatalogKind.Table, name), token)));
        var path = directory.File("book.xlsx");
        _ = await ExportRun.SaveAsync(ExportFormat.ForPath(path)!, ExportOptions.Default, [new(path, tables)], false, new Progress<WorkProgress>(), CancellationToken.None);
        await WorkbookNames.AddAsync(path, "<definedName name=\"Few\">people!$A$1:$A$2</definedName>");
        await using var source = await ImportSource.OpenAsync([path], CancellationToken.None);
        await Assert.That(string.Join(',', source.Items)).IsEqualTo("people,towns,Few,All 2 together (.xlsx)");
        var all = source.Items[^1];
        var rows = await all.OpenAsync(new(null), CancellationToken.None);
        await Assert.That(rows.Sample.Count).IsEqualTo(Files);
    }

    /// <summary>Reads a range of a worksheet.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    public async Task RangeIsSelected()
    {
        using var directory = new TemporaryDirectory();
        await using var session = SourceFactory.CreateMemory(1);
        var result = await session.ExecuteAsync("SELECT 1 AS id, 'one' AS name UNION ALL SELECT 2, 'two' UNION ALL SELECT 3, 'three' ORDER BY 1", CancellationToken.None);
        var path = directory.File("book.xlsx");
        await ExportFormat.ForPath(path)!.SaveAsync(result.Rows!, path, CancellationToken.None);
        await using var source = await ImportSource.OpenAsync([path], CancellationToken.None);
        await Assert.That(source.Items[0].HasRange).IsTrue();
        var rows = await source.Items[0].OpenAsync(new(null, "B1:B3"), CancellationToken.None);
        await Assert.That(rows.Columns.Count).IsEqualTo(1);
        await Assert.That(rows.Sample.Count).IsEqualTo(FileRows);
        await Assert.That(rows.Sample[1].Values[0]).IsEqualTo("two");
    }

    /// <summary>Whole numbers, exact numbers, results of calculations and dates of a worksheet get their own types.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    public async Task CellTypesAreGuessed()
    {
        using var directory = new TemporaryDirectory();
        await using var native = SourceFactory.CreateMemory(1);
        var result = await native.ExecuteAsync(
            "SELECT i AS id, CAST(i * 0.1 AS DECIMAL(9,1)) AS price, i / 3.0e0 AS part, DATE '2026-01-31' AS day, TIMESTAMP '2026-01-31 00:00:00' + INTERVAL (i) MINUTE AS at FROM range(0, 2) AS r(i)",
            CancellationToken.None);
        var path = directory.File("cells.xlsx");
        await ExportFormat.ForPath(path)!.SaveAsync(result.Rows!, path, CancellationToken.None);
        await using var source = await ImportSource.OpenAsync([path], CancellationToken.None);
        var rows = await source.Items[0].OpenAsync(new(null), CancellationToken.None);
        await Assert.That(Types(ImportMapping.ForNew(rows, CultureInfo.InvariantCulture, null))).IsEqualTo("BIGINT DECIMAL(28,1) DOUBLE DATE TIMESTAMP");
        await using var session = await SourceFactory.OpenSqliteAsync(directory.File("cells.db"), true, CancellationToken.None);
        var columns = ImportMapping.ForNew(rows, CultureInfo.InvariantCulture, ProviderDialect.Sqlite);
        _ = await RunAsync(new(rows, columns, session, new(CatalogKind.Table, "cells"), ImportMode.Create, CultureInfo.InvariantCulture));
        await Assert.That(await SessionReader.TextAsync(session, "SELECT id, price, typeof(part), day, at FROM cells"))
            .IsEqualTo("0|0|real|2026-01-31|2026-01-31 00:00:00;1|0.1|real|2026-01-31|2026-01-31 00:01:00");
    }

    /// <summary>Joins the types of columns.</summary>
    /// <param name="columns">Columns.</param>
    /// <returns>Types in their order.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string Types(ImportColumn[] columns) => string.Join(' ', Array.ConvertAll(columns, static column => column.Type));

    /// <summary>Writes a file and reads its first rows.</summary>
    /// <param name="directory">Directory.</param>
    /// <param name="name">Name of the file.</param>
    /// <param name="text">Content.</param>
    /// <returns>Rows.</returns>
    private static async Task<RawRows> ReadAsync(TemporaryDirectory directory, string name, string text)
    {
        var path = directory.File(name);
        await File.WriteAllTextAsync(path, text);
        await using var source = await ImportSource.OpenAsync([path], CancellationToken.None);
        return await source.Items[0].OpenAsync(new(source.Items[0].Text), CancellationToken.None);
    }

    /// <summary>Describes the columns of a new table with a key and an approximate price.</summary>
    /// <param name="rows">Rows.</param>
    /// <param name="session">Destination.</param>
    /// <param name="type">Type of the last column on ReactiveDB.</param>
    /// <returns>Columns.</returns>
    private static ImportColumn[] Columns(RawRows rows, IDataSession session, string type)
    {
        var provider = TransferSource.ProviderOf(session);
        var columns = ImportMapping.ForNew(rows, CultureInfo.InvariantCulture, provider);
        columns[^1] = columns[^1] with { Type = provider?.Types.Double ?? type };
        return columns;
    }

    /// <summary>Runs an import without a progress display.</summary>
    /// <param name="plan">Import.</param>
    /// <returns>Outcome.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static Task<ImportResult> RunAsync(ImportPlan plan) => ImportRun.RunAsync(plan, new Progress<WorkProgress>(), CancellationToken.None);

    /// <summary>Writes the query that reads the stored rows of a destination.</summary>
    /// <param name="scope">Destination.</param>
    /// <returns>SQL.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string Sql((IDataSession Session, CatalogItem Item, IAsyncDisposable Owner) scope) =>
        Stored.Replace(Items, scope.Item.Schema is { } schema ? $"{schema}.{Items}" : Items, StringComparison.Ordinal);

    /// <summary>Opens a destination.</summary>
    /// <param name="adapter">Adapter, or an empty string for ReactiveDB.</param>
    /// <returns>Destination, or null when the server is not available.</returns>
    private static async Task<(IDataSession Session, CatalogItem Item, IAsyncDisposable Owner)?> OpenAsync(string adapter)
    {
        if (adapter.Length == 0)
        {
            var session = SourceFactory.CreateMemory(1);
            return (session, new(CatalogKind.Table, Items), session);
        }

        return await Servers.TryOpenAsync(adapter) is { } scope
            ? (scope.Session, new(CatalogKind.Table, Items, scope.Schema), scope)
            : null;
    }
}
