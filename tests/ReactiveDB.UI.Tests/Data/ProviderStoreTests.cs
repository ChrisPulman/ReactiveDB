// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data.Common;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Tests.Data;

/// <summary>Checks rows stored in new and existing relational tables.</summary>
public sealed class ProviderStoreTests
{
    /// <summary>Destination table.</summary>
    private const string Table = "items";

    /// <summary>Destination columns.</summary>
    private const string Columns = "id,name";

    /// <summary>Key column.</summary>
    private const string Key = "id";

    /// <summary>Reads the table in order.</summary>
    private const string Read = "SELECT id, name FROM items ORDER BY id";

    /// <summary>Counts the rows.</summary>
    private const string Count = "SELECT count(*) AS n FROM items";

    /// <summary>Creates a table with two rows and no index.</summary>
    private const string Setup = "CREATE TABLE items(id INTEGER, name VARCHAR(20)); INSERT INTO items VALUES (1, 'one'), (2, 'two')";

    /// <summary>Rows of the created table.</summary>
    private const string Stored = "1|one;2|two";

    /// <summary>Text that a column with days refuses.</summary>
    private const string NoDay = "not a day";

    /// <summary>Rows of the long checks, which need many statements.</summary>
    private const int Many = 25_000;

    /// <summary>Every portable value is read back unchanged, including text that the wire formats mark specially.</summary>
    /// <param name="adapter">Adapter name.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodDataSource(typeof(Servers), nameof(Servers.All))]
    public async Task KeepsEveryValue(string adapter)
    {
        await using var scope = await Servers.OpenAsync(adapter);
        const string names = "a,b,c,d,e,f,g,h,i,j,k,l";
        const string instant = "2024-02-29 21:59:59.999999";
        var stamp = new DateTime(2024, 3, 1, 0, 0, 0, DateTimeKind.Unspecified).AddMicroseconds(-1);
        const double real = 0.30000000000000004;
        const decimal narrow = 12345.0000000001M;
        const decimal wide = 1234567.0000000001M;

        // SQLite has no exact number type. It keeps 15 digits.
        var exact = adapter is Servers.Sqlite ? narrow : wide;
        const string text = "it's \"quoted\"\tand\nbroken\r\n\\N \\\\ \u00e9 \U0001D11E {}[]@p1:x;--";
        object?[] row =
        [
            true, int.MinValue, long.MaxValue, real, exact, text, "\0\\\u007f\n"u8.ToArray(), Guid.Parse("0f8fad5b-d9cb-469f-a165-70867728950e"), DateOnly.FromDateTime(stamp),
            TimeOnly.FromDateTime(stamp), stamp, DateTimeOffset.Parse($"{instant}Z", System.Globalization.CultureInfo.InvariantCulture).ToOffset(TimeSpan.FromHours(1)),
        ];
        Type[] types =
        [
            typeof(bool), typeof(int), typeof(long), typeof(double), typeof(decimal), typeof(string), typeof(byte[]), typeof(Guid), typeof(DateOnly), typeof(TimeOnly), typeof(DateTime),
            typeof(DateTimeOffset),
        ];
        var columns = names.Split(',');
        var rows = new RowShape(columns, types, new[] { row, new object?[row.Length] }.ToAsyncEnumerable());
        _ = await scope.Session.StoreAsync(StoreRows.Request(Table, StoreMode.Create, names), rows, new Progress<long>(), CancellationToken.None);
        var expected = Array.ConvertAll(row, CellText.Format);
        var stored = (await SessionReader.TextAsync(scope.Session, $"SELECT {names} FROM items WHERE a IS NOT NULL")).Split('|');
        foreach (var index in Enumerable.Range(0, expected.Length))
        {
            await Assert.That(Comparable(columns[index], stored[index])).IsEqualTo(Comparable(columns[index], expected[index])).Because($"column {columns[index]} must keep its value");
        }

        await Assert.That(await SessionReader.TextAsync(scope.Session, $"SELECT {names} FROM items WHERE a IS NULL")).IsEqualTo(string.Join('|', Enumerable.Repeat("NULL", row.Length)));

        // SQLite stores booleans as numbers and identifiers in capitals, and the servers return an instant in UTC.
        static string Comparable(string column, string value) => column switch
        {
            "a" => value.Replace("true", "1", StringComparison.Ordinal),
            "h" => value.ToUpperInvariant(),
            "l" => value.Replace("22:59", "21:59", StringComparison.Ordinal)[..instant.Length],
            _ => value,
        };
    }

    /// <summary>Declared types, required values, defaults and keys become part of a new table.</summary>
    /// <param name="adapter">Adapter name.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodDataSource(typeof(Servers), nameof(Servers.All))]
    public async Task CreatesDeclaredTable(string adapter)
    {
        await using var scope = await Servers.OpenAsync(adapter);
        ColumnModel[] columns = [new(Key, "SMALLINT"), new("name", string.Empty), new("odd \"`]", "VARCHAR(10)", true), new("state", "INTEGER", false, "7")];
        var request = new StoreRequest(new(CatalogKind.Table, "Item list", scope.Schema), StoreMode.Create, columns, [Key, "name"]);
        var rows = StoreRows.Shape("w,x,y,z", "1|a|b|1;1|c|d|2", typeof(int), typeof(string), typeof(string), typeof(int));
        _ = await scope.Session.StoreAsync(request, rows, new Progress<long>(), CancellationToken.None);
        var table = scope.Dialect.Relation(request.Table);
        _ = await SessionReader.TextAsync(scope.Session, $"INSERT INTO {table} ({scope.Dialect.Quote(Key)}, {scope.Dialect.Quote("name")}, {scope.Dialect.Quote("odd \"`]")}) VALUES (2, 'a', 'e')");
        await Assert.That(await SessionReader.TextAsync(scope.Session, $"SELECT * FROM {table} ORDER BY 1, 2")).IsEqualTo("1|a|b|1;1|c|d|2;2|a|e|7");
        foreach (var values in new[] { "(1, 'a', 'x', 1)", "(3, 'a', NULL, 1)", "(3, NULL, 'x', 1)" })
        {
            await Assert.That(() => SessionReader.TextAsync(scope.Session, $"INSERT INTO {table} VALUES {values}")).Throws<DbException>();
        }
    }

    /// <summary>Rows are added to an existing table or replace its rows, and an empty source is a valid replacement.</summary>
    /// <param name="adapter">Adapter name.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodDataSource(typeof(Servers), nameof(Servers.All))]
    public async Task AppendsAndReplaces(string adapter)
    {
        await using var scope = await Servers.OpenAsync(adapter);
        _ = await SessionReader.TextAsync(scope.Session, Setup);
        await Assert.That(await StoreAsync(scope, StoreMode.Append, "3|three;4|NULL")).IsEqualTo("2");
        await Assert.That(await SessionReader.TextAsync(scope.Session, Read)).IsEqualTo($"{Stored};3|three;4|NULL");
        await Assert.That(await StoreAsync(scope, StoreMode.Replace, "9|nine")).IsEqualTo("1");
        await Assert.That(await SessionReader.TextAsync(scope.Session, Read)).IsEqualTo("9|nine");
        await Assert.That(await StoreAsync(scope, StoreMode.Replace, string.Empty)).IsEqualTo("0");
        await Assert.That(await SessionReader.TextAsync(scope.Session, Count)).IsEqualTo("0");
        await Assert.That(() => StoreAsync(scope, StoreMode.Create, "1|x")).Throws<DbException>();
        await Assert.That(await SessionReader.TextAsync(scope.Session, Count)).IsEqualTo("0");
    }

    /// <summary>Existing rows are kept or changed by their key, with or without an index, and the first or last of several equal keys counts.</summary>
    /// <param name="adapter">Adapter name.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodDataSource(typeof(Servers), nameof(Servers.All))]
    public async Task MergesByKey(string adapter)
    {
        await using var scope = await Servers.OpenAsync(adapter);
        _ = await SessionReader.TextAsync(scope.Session, Setup);
        await Assert.That(await StoreAsync(scope, StoreMode.Append, "2|new;3|first;3|last", Key, KeyConflict.Skip)).IsEqualTo("1");
        await Assert.That(await SessionReader.TextAsync(scope.Session, Read)).IsEqualTo($"{Stored};3|first");
        await Assert.That(await StoreAsync(scope, StoreMode.Append, "1|one;3|x;3|y;4|four", Key, KeyConflict.Update)).IsEqualTo("3");
        await Assert.That(await SessionReader.TextAsync(scope.Session, Read)).IsEqualTo($"{Stored};3|y;4|four");
        await Assert.That(await StoreAsync(scope, StoreMode.Append, "NULL|a;NULL|b", Key, KeyConflict.Update)).IsEqualTo("2");
        await Assert.That(await SessionReader.TextAsync(scope.Session, Count)).IsEqualTo("6");
        await Assert.That(await StoreAsync(scope, StoreMode.Append, "1|one;5|five", "id,name", KeyConflict.Update)).IsEqualTo("1");
        _ = await SessionReader.TextAsync(scope.Session, "DROP TABLE items");
        await Assert.That(await StoreAsync(scope, StoreMode.Create, "1|a;1|b;2|c", Key, KeyConflict.Skip)).IsEqualTo("2");
        await Assert.That(await SessionReader.TextAsync(scope.Session, Read)).IsEqualTo("1|a;2|c");
        await Assert.That(() => StoreAsync(scope, StoreMode.Append, "3|x;1|y", Key)).Throws<DbException>();
        await Assert.That(await SessionReader.TextAsync(scope.Session, Read)).IsEqualTo("1|a;2|c");
    }

    /// <summary>A failure or cancellation in the middle leaves the destination as it was, and the source is closed.</summary>
    /// <param name="adapter">Adapter name.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodDataSource(typeof(Servers), nameof(Servers.All))]
    public async Task FailureChangesNothing(string adapter)
    {
        await using var scope = await Servers.OpenAsync(adapter);
        _ = await SessionReader.TextAsync(scope.Session, Setup);
        foreach (var mode in new[] { StoreMode.Append, StoreMode.Replace })
        {
            await Assert.That(() => ManyAsync(scope, Table, mode, static () => throw new IOException(), CancellationToken.None)).Throws<IOException>();
            using var canceling = new CancellationTokenSource();
            await Assert.That(() => ManyAsync(scope, Table, mode, canceling.Cancel, canceling.Token)).Throws<OperationCanceledException>();
            await Assert.That(await SessionReader.TextAsync(scope.Session, Read)).IsEqualTo(Stored);
        }

        await Assert.That(() => ManyAsync(scope, "created", StoreMode.Create, static () => throw new IOException(), CancellationToken.None)).Throws<IOException>();
        await Assert.That(await ManyAsync(scope, "created", StoreMode.Create, null, CancellationToken.None)).IsEqualTo($"{Many}");
        await Assert.That(await SessionReader.TextAsync(scope.Session, "SELECT count(*) AS n, count(DISTINCT id) AS d, max(name) AS m FROM created")).IsEqualTo($"{Many}|{Many}|row 9999");
        await Assert.That(await SessionReader.TextAsync(scope.Session, Read)).IsEqualTo(Stored);
    }

    /// <summary>The progress grows to the number of rows.</summary>
    /// <param name="adapter">Adapter name.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodDataSource(typeof(Servers), nameof(Servers.All))]
    public async Task ReportsProgress(string adapter)
    {
        await using var scope = await Servers.OpenAsync(adapter);
        var progress = new ProgressLog();
        var rows = new RowShape(Columns.Split(','), [typeof(int), typeof(string)], StoreRows.NumberedAsync(Many));
        _ = await scope.Session.StoreAsync(StoreRows.Request(Table, StoreMode.Create, Columns), rows, progress, CancellationToken.None);
        await Assert.That(progress.Values.Count).IsGreaterThan(1);
        await Assert.That(progress.Values).IsInOrder();
        await Assert.That(progress.Values[^1]).IsEqualTo(Many);
    }

    /// <summary>Requests that cannot work are refused in plain words before anything changes.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RefusesIncompleteRequests()
    {
        await using var scope = await Servers.OpenAsync(Servers.Sqlite);
        _ = await SessionReader.TextAsync(scope.Session, Setup);
        await Assert.That(() => StoreAsync(scope, StoreMode.Replace, "1|a", string.Empty, KeyConflict.Update)).Throws<ArgumentException>();
        await Assert.That(() => StoreAsync(scope, StoreMode.Replace, "1|a", "other")).Throws<ArgumentException>();
        var request = StoreRows.Request(Table, StoreMode.Replace, Columns);
        var rows = StoreRows.Shape(Key, "1", typeof(int));
        await Assert.That(async () => await scope.Session.StoreAsync(request, rows, new Progress<long>(), CancellationToken.None)).Throws<ArgumentException>();
        await Assert.That(await SessionReader.TextAsync(scope.Session, Read)).IsEqualTo(Stored);
    }

    /// <summary>PostgreSQL reads text as the type of its column, and assigns the next free number afterwards.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FitsPostgreSqlColumns()
    {
        await using var scope = await Servers.TryOpenAsync(Servers.PostgreSql);
        if (scope is null)
        {
            return;
        }

        _ = await SessionReader.TextAsync(scope.Session, "CREATE TABLE items(id INTEGER GENERATED ALWAYS AS IDENTITY PRIMARY KEY, day DATE, spans INTERVAL, tags TEXT[], data JSONB)");
        const string names = "day,spans,tags,data,id";
        var request = StoreRows.Request(Table, StoreMode.Append, names, Key, KeyConflict.Update);
        request = request with { Columns = [.. request.Columns.SkipLast(1), new(Key, string.Empty, IsIdentity: true)] };
        await Assert.That(await TextAsync("2024-02-29", "1 mon 2 days", "{a,\"b c\"}", "{\"x\": [1, null]}", "41")).IsEqualTo(1);
        _ = await SessionReader.TextAsync(scope.Session, "INSERT INTO items(day) VALUES (NULL)");
        await Assert.That(await SessionReader.TextAsync(scope.Session, "SELECT id, day::text, spans::text, tags[2], data ->> 'x' FROM items ORDER BY id"))
            .IsEqualTo("41|2024-02-29|1 mon 2 days|b c|[1, null];42|NULL|NULL|NULL|NULL");
        var error = await Assert.That(() => TextAsync(NoDay, null, null, null, "50")).Throws<DbException>();
        await Assert.That(error!.Message).Contains(NoDay);

        async Task<long> TextAsync(params object?[] row)
        {
            var rows = new RowShape(names.Split(','), Array.ConvertAll(row, static _ => typeof(string)), new[] { row }.ToAsyncEnumerable());
            return await scope.Session.StoreAsync(request, rows, new Progress<long>(), CancellationToken.None);
        }
    }

    /// <summary>SQL Server reads text as the type of its column, keeps the numbers of the rows, and assigns the next free number afterwards.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FitsSqlServerColumns()
    {
        await using var scope = await Servers.TryOpenAsync(Servers.SqlServer);
        if (scope is null)
        {
            return;
        }

        _ = await SessionReader.TextAsync(scope.Session, "CREATE TABLE items(id int IDENTITY PRIMARY KEY, day date, mark uniqueidentifier, price money, data xml, version rowversion)");
        const string names = "day,mark,price,data,id";
        var request = StoreRows.Request(Table, StoreMode.Append, names, Key, KeyConflict.Update);
        request = request with { Columns = [.. request.Columns.SkipLast(1), new(Key, string.Empty, IsIdentity: true)] };
        await Assert.That(await TextAsync("2024-02-29", "123e4567-e89b-12d3-a456-426614174000", "12.5", "<a>é</a>", "41")).IsEqualTo(1);
        _ = await SessionReader.TextAsync(scope.Session, "INSERT INTO items(day) VALUES (NULL)");
        await Assert.That(await SessionReader.TextAsync(scope.Session, "SELECT id, day, mark, price, data FROM items ORDER BY id"))
            .IsEqualTo("41|2024-02-29|123e4567-e89b-12d3-a456-426614174000|12.5000|<a>é</a>;42|NULL|NULL|NULL|NULL");
        await Assert.That(() => TextAsync(NoDay, null, null, null, "50")).Throws<DbException>();
        await Assert.That(await SessionReader.TextAsync(scope.Session, "SELECT COUNT(*) FROM items")).IsEqualTo("2");

        async Task<long> TextAsync(params object?[] row)
        {
            var rows = new RowShape(names.Split(','), Array.ConvertAll(row, static _ => typeof(string)), new[] { row }.ToAsyncEnumerable());
            return await scope.Session.StoreAsync(request, rows, new Progress<long>(), CancellationToken.None);
        }
    }

    /// <summary>MySQL rejects values it would shorten, and tables whose rows could not be restored are not replaced.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ProtectsMySqlTables()
    {
        await using var scope = await Servers.TryOpenAsync(Servers.MySql);
        if (scope is null)
        {
            return;
        }

        _ = await SessionReader.TextAsync(scope.Session, Setup);
        await Assert.That(() => StoreAsync(scope, StoreMode.Append, $"3|{new string('x', Many)}")).Throws<DbException>();
        await Assert.That(await StoreAsync(scope, StoreMode.Append, "0|zero")).IsEqualTo("1");
        await Assert.That(await SessionReader.TextAsync(scope.Session, Read)).IsEqualTo($"0|zero;{Stored}");
        _ = await SessionReader.TextAsync(scope.Session, "ALTER TABLE items ENGINE = MyISAM");
        await Assert.That(() => StoreAsync(scope, StoreMode.Replace, "1|x")).Throws<InvalidOperationException>();
        await Assert.That(await SessionReader.TextAsync(scope.Session, Count)).IsEqualTo("3");
    }

    /// <summary>Stores compact rows.</summary>
    /// <param name="scope">Destination.</param>
    /// <param name="mode">Treatment of the table.</param>
    /// <param name="rows">Rows as text.</param>
    /// <param name="key">Comma-separated key columns, or an empty string.</param>
    /// <param name="conflict">Treatment of an existing key.</param>
    /// <returns>The number of stored rows as text.</returns>
    private static async Task<string> StoreAsync(ServerScope scope, StoreMode mode, string rows, string key = "", KeyConflict conflict = KeyConflict.Stop)
    {
        var request = StoreRows.Request(Table, mode, Columns, key, conflict);
        return $"{await scope.Session.StoreAsync(request, StoreRows.Shape(Columns, rows, typeof(int), typeof(string)), new Progress<long>(), CancellationToken.None)}";
    }

    /// <summary>Stores many rows from a source that ends with an action.</summary>
    /// <param name="scope">Destination.</param>
    /// <param name="table">Table name.</param>
    /// <param name="mode">Treatment of the table.</param>
    /// <param name="end">Runs after the last row, or null.</param>
    /// <param name="cancellationToken">Undoes the work.</param>
    /// <returns>The number of stored rows as text.</returns>
    private static async Task<string> ManyAsync(ServerScope scope, string table, StoreMode mode, Action? end, CancellationToken cancellationToken)
    {
        var rows = new RowShape(Columns.Split(','), [typeof(int), typeof(string)], StoreRows.NumberedAsync(Many, end, cancellationToken));
        return $"{await scope.Session.StoreAsync(StoreRows.Request(table, mode, Columns), rows, new Progress<long>(), cancellationToken)}";
    }
}
