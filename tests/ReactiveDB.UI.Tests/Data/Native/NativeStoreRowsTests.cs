// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;

using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Tests.Data.Native;

/// <summary>Checks rows stored in new and existing tables.</summary>
public sealed class NativeStoreRowsTests
{
    /// <summary>Key column.</summary>
    private const string Id = "id";

    /// <summary>Source columns.</summary>
    private const string Names = "id,name";

    /// <summary>Name of the destination.</summary>
    private const string Table = "people";

    /// <summary>Two rows, the first of which exists already.</summary>
    private const string Two = "1|new;4|four";

    /// <summary>Reads the destination.</summary>
    private const string Query = "SELECT * FROM people ORDER BY id";

    /// <summary>Rows that need several statements.</summary>
    private const int Many = 2500;

    /// <summary>Columns of the destination.</summary>
    private static readonly ColumnModel[] Columns = [new(Id, "INTEGER", true), new("name", "VARCHAR")];

    /// <summary>Rows whose values are converted to the declared types.</summary>
    private static readonly object?[][] Typed =
    [
        ["7", "1.50", "2026-01-31", "yes", "[\"a\",\"b'c\"]", new byte[] { 1, 0xFF }], [8, 2, new DateTime(2026, 2, 1, 0, 0, 0, DateTimeKind.Utc), 0, null, null],
    ];

    /// <summary>Every treatment of existing rows gives the documented result.</summary>
    /// <param name="mode">Treatment of the table.</param>
    /// <param name="conflict">Treatment of existing keys.</param>
    /// <param name="expected">Final rows.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(nameof(StoreMode.Append), nameof(KeyConflict.Skip), "1|one;2|two;4|four")]
    [Arguments(nameof(StoreMode.Append), nameof(KeyConflict.Update), "1|new;2|two;4|four")]
    [Arguments(nameof(StoreMode.Replace), nameof(KeyConflict.Stop), "1|new;4|four")]
    [Arguments(nameof(StoreMode.Replace), nameof(KeyConflict.Update), "1|new;4|four")]
    public async Task StoresInExistingTable(string mode, string conflict, string expected)
    {
        await using var session = await CreateAsync();
        var request = new StoreRequest(Item(), Enum.Parse<StoreMode>(mode), Columns, [Id], Enum.Parse<KeyConflict>(conflict));
        await Assert.That(await StoreAsync(session, request, Two)).IsGreaterThan(0);
        await Assert.That(await SessionReader.TextAsync(session, Query)).IsEqualTo(expected);
    }

    /// <summary>A new table has the declared types, key, defaults and required columns.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CreatesTable()
    {
        await using var session = SourceFactory.CreateMemory(1);
        _ = await SessionReader.TextAsync(session, "CREATE SCHEMA k");
        ColumnModel[] columns = [new(Id, "BIGINT", true), new("price", "DECIMAL(10,2)", true, "0"), new("day", "DATE"), new("ok", "BOOLEAN"), new("tags", "VARCHAR[]"), new("raw", "BLOB")];
        var request = new StoreRequest(new(CatalogKind.Table, Table, "k"), StoreMode.Create, columns, [Id]);
        var shape = await RowShape.InferAsync(SessionReader.Rows("id,price,day,ok,tags,raw", Typed), CancellationToken.None);
        await Assert.That(await session.StoreAsync(request, shape, new Progress<long>(), CancellationToken.None)).IsEqualTo(Typed.Length);
        await Assert.That(await SessionReader.TextAsync(session, "SELECT id, price, day, ok, tags[2] AS tag, hex(raw) AS raw FROM k.people ORDER BY id"))
            .IsEqualTo("7|1.50|2026-01-31|true|b'c|01FF;8|2.00|2026-02-01|false|NULL|NULL");
        await Assert.That(await SessionReader.TextAsync(session, "INSERT INTO k.people (id) VALUES (9) RETURNING price")).IsEqualTo("0.00");
        await Assert.That(() => session.ExecuteAsync("INSERT INTO k.people (id) VALUES (9)", CancellationToken.None).AsTask()).Throws<Exception>();
    }

    /// <summary>A bad row is named with its position and leaves the table unchanged.</summary>
    /// <param name="rows">Source rows.</param>
    /// <param name="message">Part of the message.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("8|eight;1.5|x", "Row 2, column 'id': '1.5' is not a valid INTEGER value.")]
    [Arguments("8|eight;9|nine;1|again", "Row 3: ")]
    [Arguments("8|eight;NULL|nobody", "Row 2: ")]
    public async Task NamesBadRow(string rows, string message)
    {
        await using var session = await CreateAsync();
        var request = new StoreRequest(Item(), StoreMode.Append, Columns, []);
        await Assert.That(() => StoreAsync(session, request, rows)).Throws<Exception>().WithMessageContaining(message);
        await Assert.That(await SessionReader.TextAsync(session, Query)).IsEqualTo("1|one;2|two");
    }

    /// <summary>Many rows are stored in groups with progress, and canceling undoes all of them.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReportsProgressAndCancels()
    {
        await using var session = await CreateAsync();
        var rows = new object?[Many][];
        for (var index = 0; index < rows.Length; index++)
        {
            rows[index] = [index + Many, $"name {index}"];
        }

        using var canceling = new CancellationTokenSource();
        var request = new StoreRequest(Item(), StoreMode.Append, Columns, []);
        var shape = await RowShape.InferAsync(SessionReader.Rows(Names, rows), CancellationToken.None);
        await Assert.That(() => session.StoreAsync(request, shape, new ActionProgress(_ => canceling.Cancel()), canceling.Token).AsTask()).Throws<OperationCanceledException>();
        await Assert.That(await SessionReader.TextAsync(session, Query)).IsEqualTo("1|one;2|two");
        long staged = 0;
        shape = await RowShape.InferAsync(SessionReader.Rows(Names, rows), CancellationToken.None);
        await Assert.That(await session.StoreAsync(request, shape, new ActionProgress(count => staged = count), CancellationToken.None)).IsEqualTo(Many);
        await Assert.That(staged).IsEqualTo(Many);
    }

    /// <summary>Chosen columns of a file are stored with the declared types, even when a late value does not fit the first ones.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ImportsChosenColumns()
    {
        using var directory = new TemporaryDirectory();
        var path = directory.File("codes.csv");
        await File.WriteAllTextAsync(path, $"code,name,rest\n{string.Concat(Enumerable.Repeat("7,seven,x\n", Many))}A1,last,y\n");
        await using var files = await FileSession.OpenAsync(path, CancellationToken.None);
        await using var session = await CreateAsync();
        var item = (await SessionReader.ItemsAsync(files, null)).GetAt(0).Value;
        files.SetTextOptions(item, files.TextOptions(item)! with { AllText = true });
        var request = new StoreRequest(Item("codes"), StoreMode.Create, [new("name", "VARCHAR"), new("code", "VARCHAR")], []);
        await Assert.That(await CopyAsync(request, "NAME", "code")).IsEqualTo(Many + 1);
        await Assert.That(await SessionReader.TextAsync(session, "SELECT name, code FROM codes WHERE code <> '7'")).IsEqualTo("last|A1");
        await Assert.That(() => CopyAsync(request, "none", "code")).Throws<ArgumentException>().WithMessageContaining("no column 'none'");

        var numbers = request with { Table = Item("numbers"), Columns = [new("code", "INTEGER")] };
        await Assert.That(() => CopyAsync(numbers, "code")).Throws<FormatException>().WithMessageContaining("'A1' is not a valid INTEGER");

        async Task<long> CopyAsync(StoreRequest target, params string[] columns)
        {
            var result = await files.ExecuteAsync(files.SelectSql(item), CancellationToken.None);
            await using var shape = await RowShape.InferAsync(result.Rows!, true, CancellationToken.None);
            return await session.StoreAsync(target, shape.Select(columns), new Progress<long>(), CancellationToken.None);
        }
    }

    /// <summary>Settings that cannot work are refused in plain words.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ExplainsBadRequests()
    {
        await using var session = await CreateAsync();
        _ = await SessionReader.TextAsync(session, "CREATE TABLE plain (id INTEGER, name VARCHAR)");
        await Assert.That(() => StoreAsync(session, new(Item("plain"), StoreMode.Append, Columns, [Id], KeyConflict.Update), Two))
            .Throws<InvalidOperationException>().WithMessageContaining("no primary key");
        await Assert.That(() => StoreAsync(session, new(Item(), StoreMode.Append, Columns, [], KeyConflict.Skip), Two)).Throws<ArgumentException>().WithMessageContaining("key columns");
        await Assert.That(() => StoreAsync(session, new(Item("bad name"), StoreMode.Create, Columns, []), Two)).Throws<ArgumentException>().WithMessageContaining("not a valid name");
    }

    /// <summary>Creates a database with two people.</summary>
    /// <returns>The session.</returns>
    private static async Task<NativeSession> CreateAsync()
    {
        var session = SourceFactory.CreateMemory(1);
        _ = await SessionReader.TextAsync(session, "CREATE TABLE people (id INTEGER PRIMARY KEY, name VARCHAR); INSERT INTO people VALUES (1, 'one'), (2, 'two')");
        return session;
    }

    /// <summary>Describes a destination in the main schema.</summary>
    /// <param name="name">Table name.</param>
    /// <returns>The entry.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static CatalogItem Item(string name = Table) => new(CatalogKind.Table, name);

    /// <summary>Stores rows written as text.</summary>
    /// <param name="session">Destination database.</param>
    /// <param name="request">Destination and treatment of existing rows.</param>
    /// <param name="rows">Rows of two columns.</param>
    /// <returns>The number of stored rows.</returns>
    private static async Task<long> StoreAsync(NativeSession session, StoreRequest request, string rows)
    {
        var shape = await RowShape.InferAsync(SessionReader.Rows(Names, rows), CancellationToken.None);
        return await session.StoreAsync(request, shape, new Progress<long>(), CancellationToken.None);
    }
}
