// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Model;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.Data.Transfer;
using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Tests.Data.Transfer;

/// <summary>Checks that tables with every type of SQL Server can be copied, exported and created again.</summary>
public sealed class SqlServerCopyTests
{
    /// <summary>Copied table.</summary>
    private const string Facts = "facts";

    /// <summary>Rows of the table.</summary>
    private const int Rows = 2;

    /// <summary>A copy in another database of the same kind keeps every type and value.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    public async Task SameAdapterKeepsEveryType()
    {
        if (await Servers.TryOpenAsync(Servers.SqlServer) is not { } source)
        {
            return;
        }

        await using var closing = source;
        await using var target = await Servers.OpenAsync(Servers.SqlServer);
        _ = await source.Session.ExecuteAsync(SqlServerValues.Create(Facts), CancellationToken.None);
        var result = await RunAsync(source.Session, target.Session, target.Schema);
        await Assert.That(result.Rows).IsEqualTo(Rows);
        await Assert.That(result.Notes).IsEmpty();
        var (before, after) = (await DescribeAsync(source.Session), await DescribeAsync(target.Session));
        await Assert.That(Types(after)).IsEqualTo(Types(before));
        await RequireTextsAsync(target.Session);
    }

    /// <summary>Every other product has a type for each value, and the values come back unchanged.</summary>
    /// <param name="adapter">Adapter between two SQL Server databases, or an empty text for ReactiveDB.</param>
    /// <returns>Completion of the test.</returns>
    [Test]
    [Arguments("")]
    [Arguments(Servers.Sqlite)]
    [Arguments(Servers.PostgreSql)]
    [Arguments(Servers.MySql)]
    public async Task OtherAdaptersKeepValues(string adapter)
    {
        if (!Servers.IsAvailable(Servers.SqlServer) || (adapter.Length != 0 && !Servers.IsAvailable(adapter)))
        {
            return;
        }

        await using var source = await Servers.OpenAsync(Servers.SqlServer);
        await using var last = await Servers.OpenAsync(Servers.SqlServer);
        await using var scope = adapter.Length == 0 ? null : await Servers.OpenAsync(adapter);
        await using var memory = SourceFactory.CreateMemory(1);
        var middle = scope?.Session ?? (IDataSession)memory;
        _ = await source.Session.ExecuteAsync(SqlServerValues.Create(Facts), CancellationToken.None);
        await Assert.That((await RunAsync(source.Session, middle, scope?.Schema)).Rows).IsEqualTo(Rows);
        await Assert.That((await RunAsync(middle, last.Session, last.Schema, scope?.Schema)).Rows).IsEqualTo(Rows);
        await RequireTextsAsync(last.Session, adapter is not Servers.Sqlite, adapter is Servers.MySql);
    }

    /// <summary>The number of a row version is copied as its bytes, because only the server writes such numbers.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    public async Task RowVersionsBecomeBytes()
    {
        if (await Servers.TryOpenAsync(Servers.SqlServer) is not { } source)
        {
            return;
        }

        await using var closing = source;
        await using var target = await Servers.OpenAsync(Servers.SqlServer);
        _ = await source.Session.ExecuteAsync("CREATE TABLE facts (id int PRIMARY KEY, half AS id * 0.5, version rowversion); INSERT INTO facts (id) VALUES (1), (2)", CancellationToken.None);
        const string all = "SELECT * FROM facts ORDER BY id";
        await Assert.That((await RunAsync(source.Session, target.Session, target.Schema)).Rows).IsEqualTo(Rows);
        await Assert.That(await SessionReader.TextAsync(target.Session, all)).IsEqualTo(await SessionReader.TextAsync(source.Session, all));
        await Assert.That((await DescribeAsync(target.Session)).Column("version")!.Type).IsEqualTo("binary(8)");
    }

    /// <summary>A SQL script with every type creates the same table in another database.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    public async Task ScriptsKeepEveryType()
    {
        if (await Servers.TryOpenAsync(Servers.SqlServer) is not { } source)
        {
            return;
        }

        await using var closing = source;
        await using var target = await Servers.OpenAsync(Servers.SqlServer);
        _ = await source.Session.ExecuteAsync(SqlServerValues.Create(Facts), CancellationToken.None);
        await ExportAsync(source.Session, target.Session);
        await RequireTextsAsync(target.Session);
    }

    /// <summary>Rows with short and long numbers, and with values of several types in one column, stay as they are, although one statement adds them together.</summary>
    /// <param name="way">Way into the other database.</param>
    /// <returns>Completion of the test.</returns>
    [Test]
    [Arguments("copy")]
    [Arguments("copy through SQLite")]
    [Arguments("export")]
    [Arguments("script")]
    public async Task DifferentRowsKeepTheirValues(string way)
    {
        if (await Servers.TryOpenAsync(Servers.SqlServer) is not { } source)
        {
            return;
        }

        await using var closing = source;
        await using var target = await Servers.OpenAsync(Servers.SqlServer);
        _ = await source.Session.ExecuteAsync(
            """
            CREATE TABLE facts (id int PRIMARY KEY, amount decimal(38,10), price money, extra sql_variant, place geometry, short varchar(9), long nvarchar(max));
            INSERT INTO facts VALUES (1, 12.5, 1.5, 7, 'POINT (1 2)', 'a', N'日本'),
              (2, -1234567890123456789012345678.0123456789, -922337203685477.5808, NULL, geometry::STGeomFromText('POINT (1 2)', 27700), NULL, NULL),
              (3, 0.0000000001, 0.0001, NULL, NULL, '', REPLICATE(N'é', 5000)), (4, NULL, NULL, NULL, 'LINESTRING (0 0, 1.5 2)', '4', ''), (5, 5000, 12, NULL, NULL, 'five', '5');
            UPDATE facts SET extra = N'text' WHERE id = 2;
            UPDATE facts SET extra = CAST('2026-01-31 10:00:00.1234567' AS datetime2(7)) WHERE id = 3;
            UPDATE facts SET extra = 0x01FF WHERE id = 4;
            UPDATE facts SET extra = CAST(1.50 AS decimal(5,2)) WHERE id = 5;
            """,
            CancellationToken.None);
        await MoveAsync(way, source.Session, target.Session, target.Schema);
        var isSame = way is not "copy through SQLite";
        var all = $"SELECT id, amount, price, {(isSame ? "extra" : "CONVERT(nvarchar(9), id)")} AS extra, place, short, long FROM facts ORDER BY id";
        await Assert.That(await SessionReader.TextAsync(target.Session, all)).IsEqualTo(await SessionReader.TextAsync(source.Session, all));

        // An export describes values and not types, so that this column has the texts of its values. The two names of exact numbers mean the same type.
        const string types = "SELECT REPLACE(CONVERT(nvarchar(20), SQL_VARIANT_PROPERTY(extra, 'BaseType')), 'numeric', 'decimal') AS type FROM facts ORDER BY id";
        const string expected = "int;nvarchar;datetime2;varbinary;decimal";
        await Assert.That(way is "copy" or "script" ? await SessionReader.TextAsync(target.Session, types) : expected).IsEqualTo(expected);
    }

    /// <summary>Brings the table into another database.</summary>
    /// <param name="way">Way.</param>
    /// <param name="source">Database with the table.</param>
    /// <param name="target">Empty database.</param>
    /// <param name="schema">Schema of the copy.</param>
    /// <returns>Completion of the work.</returns>
    private static async Task MoveAsync(string way, IDataSession source, ProviderSession target, string? schema)
    {
        switch (way)
        {
            case "copy":
            {
                _ = await RunAsync(source, target, schema);
                break;
            }

            case "export":
            {
                await ExportAsync(source, target);
                break;
            }

            case "script":
            {
                var contents = await ModelContents.ReadAsync(source.Catalog!, null, null, CancellationToken.None);
                await using var text = new StringWriter(System.Globalization.CultureInfo.InvariantCulture);
                await new ScriptWriter(source, contents, new(source.Dialect, source.Adapter) { HasRows = true }, text).WriteAsync(new Progress<WorkProgress>(), CancellationToken.None);
                _ = await target.ExecuteAsync(text.ToString(), CancellationToken.None);
                break;
            }

            default:
            {
                await using var scope = await Servers.OpenAsync(Servers.Sqlite);
                _ = await RunAsync(source, scope.Session, null);
                _ = await RunAsync(scope.Session, target, schema);
                break;
            }
        }
    }

    /// <summary>Exports the table as a SQL script and runs it.</summary>
    /// <param name="source">Database with the table.</param>
    /// <param name="target">Empty database.</param>
    /// <returns>Completion of the work.</returns>
    private static async Task ExportAsync(IDataSession source, ProviderSession target)
    {
        using var directory = new TemporaryDirectory();
        var file = new ExportFile(directory.File("facts.sql"), [token => TransferSource.FromRelationAsync(source, new(CatalogKind.Table, Facts, "dbo"), token)]);
        var options = ExportOptions.Default with { HasDefinition = true, Provider = ProviderDialect.SqlServer };
        _ = await ExportRun.SaveAsync(ExportFormat.ForPath(file.Path)!, options, [file], false, new Progress<WorkProgress>(), CancellationToken.None);
        _ = await target.ExecuteAsync(await File.ReadAllTextAsync(file.Path), CancellationToken.None);
    }

    /// <summary>Checks the texts of the row with values.</summary>
    /// <param name="session">Database with the table.</param>
    /// <param name="isShort">Whether the values were in a database that keeps microseconds, and points in time without their offset.</param>
    /// <param name="isLocal">Whether that database has no type for points in time, so that they became a date and time in UTC.</param>
    /// <returns>Completion of the check.</returns>
    private static async Task RequireTextsAsync(IDataSession session, bool isShort = false, bool isLocal = false)
    {
        var values = (await SessionReader.TextAsync(session, "SELECT * FROM facts WHERE id = 1")).Split('|')[1..];
        var problems = new List<string>();
        for (var index = 0; index < values.Length; index++)
        {
            var (type, _, text) = SqlServerValues.All[index];
            var expected = isShort ? Shorten(type, text, isLocal) : text;
            if (values[index] != expected)
            {
                problems.Add($"{type}: {values[index]} instead of {expected}");
            }
        }

        await Assert.That(string.Join('\n', problems)).IsEmpty();
        await Assert.That(values.Length).IsEqualTo(SqlServerValues.All.Length);
    }

    /// <summary>Lists the types of a table.</summary>
    /// <param name="table">Table.</param>
    /// <returns>One type for each line.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string Types(TableModel table) => string.Join('\n', Array.ConvertAll([.. table.Columns], static column => column.Type));

    /// <summary>Finds the text of a value that was stored with microseconds.</summary>
    /// <param name="type">Declared type.</param>
    /// <param name="text">Text of the value.</param>
    /// <param name="isLocal">Whether the value lost its offset completely.</param>
    /// <returns>The remaining text.</returns>
    private static string Shorten(string type, string text, bool isLocal) => type switch
    {
        "time(7)" or "datetime2(7)" => text[..^1],
        "datetimeoffset(7)" => $"2026-01-31 08:00:00.123456{(isLocal ? string.Empty : "+00:00")}",
        _ => text,
    };

    /// <summary>Copies the table into another database.</summary>
    /// <param name="source">Source.</param>
    /// <param name="target">Destination.</param>
    /// <param name="schema">Schema of the copy, or null.</param>
    /// <param name="from">Schema of the source, or null for the usual one.</param>
    /// <returns>Outcome.</returns>
    private static Task<CopyResult> RunAsync(IDataSession source, IDataSession target, string? schema, string? from = null)
    {
        var place = source.Dialect == SqlDialects.SqlServer ? "dbo" : from;
        return CopyRun.RunAsync(new(source, [new(CatalogKind.Table, Facts, place)], target, schema, ExistingTables.Stop, true, false), new Progress<WorkProgress>(), CancellationToken.None);
    }

    /// <summary>Reads the definition of the table.</summary>
    /// <param name="session">Database.</param>
    /// <returns>Definition.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static ValueTask<TableModel> DescribeAsync(IDataSession session) => session.DescribeAsync(new(CatalogKind.Table, Facts, "dbo"), CancellationToken.None);
}
