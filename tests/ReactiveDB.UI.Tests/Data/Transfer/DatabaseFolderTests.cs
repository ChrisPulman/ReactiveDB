// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.Data.Transfer;
using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Tests.Data.Transfer;

/// <summary>Checks the export and import of whole databases as folders.</summary>
public sealed class DatabaseFolderTests
{
    /// <summary>Database with two schemas and every kind of object.</summary>
    private const string Shop = """
        CREATE SCHEMA sales;
        CREATE TABLE people (id INTEGER PRIMARY KEY, name VARCHAR NOT NULL, tags VARCHAR[], amount DECIMAL(10,2), at TIMESTAMP, big HUGEINT);
        CREATE TABLE sales.orders (id INTEGER PRIMARY KEY, person INTEGER REFERENCES people(id), CHECK (id > 0));
        CREATE INDEX orders_person ON sales.orders (person);
        CREATE VIEW sales.latest AS SELECT id FROM sales.orders;
        CREATE SEQUENCE numbers START 5;
        CREATE MACRO twice(a) AS a * 2;
        CREATE MACRO raised(a, extra := 3) AS twice(a) + extra;
        CREATE MACRO sales.of_person(wanted) AS TABLE SELECT id FROM sales.orders WHERE person = wanted;
        CREATE VIEW doubled AS SELECT raised(id) AS value FROM people;
        INSERT INTO people VALUES (1, 'Ann', ['a', 'b'], 1.50, TIMESTAMP '2026-01-02 03:04:05.123456', 7), (2, 'Bruno', NULL, NULL, NULL, NULL);
        INSERT INTO sales.orders VALUES (1, 1), (2, 2);
        """;

    /// <summary>New database that receives a folder.</summary>
    private const string CopyFile = "copy.dbrx";

    /// <summary>Rows of the tables that refer to each other.</summary>
    private const long Members = 2;

    /// <summary>Rows of both tables.</summary>
    private const long Rows = 4;

    /// <summary>Reads the imported tables.</summary>
    private const string All = "SELECT p.name, p.tags[2], p.amount, p.at, o.id FROM people p JOIN sales.orders o ON o.person = p.id ORDER BY o.id";

    /// <summary>Names and parameters of the macros.</summary>
    private const string Macros = "SELECT schema_name, function_name, parameters FROM reactivedb_functions() WHERE internal = false ORDER BY function_name";

    /// <summary>Writes a database, reads it into a new file, and refuses to read it twice.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    public async Task DatabaseSurvivesFolder()
    {
        using var directory = new TemporaryDirectory();
        var folder = Path.Combine(directory.Path, "Ann's shop");
        await using var source = SourceFactory.CreateMemory(1);
        _ = await source.ExecuteAsync(Shop, CancellationToken.None);
        var working = source.WorkingFolder;
        var limits = await DatabaseFolder.LimitsAsync(source, CancellationToken.None);
        await Assert.That(string.Join(',', limits.NotCsv)).IsEqualTo("people.tags (VARCHAR[])");
        await Assert.That(string.Join(',', limits.NotParquet)).IsEqualTo("people.big (HUGEINT)");

        await Assert.That(await DatabaseFolder.ExportAsync(source, folder, DatabaseFolder.Json, CancellationToken.None)).IsEqualTo(Rows);
        await Assert.That(source.WorkingFolder).IsEqualTo(working);
        await Assert.That(async () => await DatabaseFolder.ExportAsync(source, folder, DatabaseFolder.Json, CancellationToken.None)).Throws<IOException>();
        var contents = await DatabaseFolder.ReadAsync(folder, CancellationToken.None);
        await Assert.That(string.Join(',', contents.Tables)).IsEqualTo("people,sales.orders");

        var path = Path.Combine(directory.Path, CopyFile);
        await using (var copy = await DatabaseFolder.CreateAsync(path, folder, CancellationToken.None))
        {
            await Assert.That(await SessionReader.TextAsync(copy, All)).IsEqualTo(await SessionReader.TextAsync(source, All));
            await Assert.That(await SessionReader.TextAsync(copy, "SELECT count(*) FROM sales.latest")).IsEqualTo("2");
            await Assert.That(await SessionReader.TextAsync(copy, Macros)).IsEqualTo(await SessionReader.TextAsync(source, Macros));
            await Assert.That(await SessionReader.TextAsync(copy, "SELECT twice(21)")).IsEqualTo("42");
            await Assert.That(await SessionReader.TextAsync(copy, "SELECT raised(4, extra := 1)")).IsEqualTo("9");
            await Assert.That(await SessionReader.TextAsync(copy, "SELECT max(value) FROM doubled")).IsEqualTo("7");
            await Assert.That(await SessionReader.TextAsync(copy, "SELECT id FROM sales.of_person(2)")).IsEqualTo("2");
            await Assert.That(async () => await DatabaseFolder.ImportAsync((NativeSession)copy, folder, CancellationToken.None)).Throws<InputException>();
        }

        File.Delete(Path.Combine(folder, "people.json"));
        await Assert.That(async () => await DatabaseFolder.CreateAsync(Path.Combine(directory.Path, "broken.dbrx"), folder, CancellationToken.None)).Throws<InputException>();
        await Assert.That(Directory.GetFileSystemEntries(directory.Path, "broken*")).IsEmpty();
    }

    /// <summary>A folder keeps roles, full-text indexes and tables that refer to each other.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    public async Task LaterObjectsSurviveFolder()
    {
        using var directory = new TemporaryDirectory();
        var folder = Path.Combine(directory.Path, "team");
        await using var source = SourceFactory.CreateMemory(1);
        foreach (var statement in new[]
        {
            "CREATE TABLE staff (id INTEGER PRIMARY KEY, team INTEGER, note VARCHAR)",
            "CREATE TABLE teams (id INTEGER PRIMARY KEY, lead INTEGER REFERENCES staff(id))",
            "INSERT INTO staff VALUES (1, 1, 'red apples')",
            "INSERT INTO teams VALUES (1, 1)",
            "ALTER TABLE staff ADD FOREIGN KEY (team) REFERENCES teams(id)",
            "PRAGMA create_fts_index('staff', 'id', 'note')",
            "CREATE ROLE reader",
        })
        {
            _ = await source.ExecuteAsync(statement, CancellationToken.None);
        }

        await Assert.That(await DatabaseFolder.ExportAsync(source, folder, DatabaseFolder.Json, CancellationToken.None)).IsEqualTo(Members);
        await using var copy = await DatabaseFolder.CreateAsync(Path.Combine(directory.Path, CopyFile), folder, CancellationToken.None);
        await Assert.That(await SessionReader.TextAsync(copy, "SELECT id FROM staff WHERE fts_main_staff.match_bm25(id, 'apples') IS NOT NULL")).IsEqualTo("1");
        await Assert.That(async () => await copy.ExecuteAsync("INSERT INTO staff VALUES (2, 9, 'pears')", CancellationToken.None)).ThrowsException();
        await Assert.That(async () => await copy.ExecuteAsync("INSERT INTO teams VALUES (2, 9)", CancellationToken.None)).ThrowsException();
    }

    /// <summary>Exact numbers, times, lists and structures come back from Parquet files as they were.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    public async Task ParquetKeepsTypes()
    {
        const string Read = "SELECT * FROM kinds ORDER BY id";
        using var directory = new TemporaryDirectory();
        var folder = Path.Combine(directory.Path, "kinds");
        await using var source = SourceFactory.CreateMemory(1);
        _ = await source.ExecuteAsync(
            """
            CREATE TABLE kinds (id INTEGER PRIMARY KEY, amount DECIMAL(10,2), at TIMESTAMP, clock TIME, tags VARCHAR[], place STRUCT(interval INTEGER, name VARCHAR));
            INSERT INTO kinds VALUES (1, 1.50, TIMESTAMP '2026-01-02 03:04:05.123456', TIME '03:04:05', ['a', NULL], {'interval': 3, 'name': 'Oslo'}), (2, NULL, NULL, NULL, NULL, NULL);
            """,
            CancellationToken.None);
        await Assert.That((await DatabaseFolder.LimitsAsync(source, CancellationToken.None)).NotParquet).IsEmpty();
        _ = await DatabaseFolder.ExportAsync(source, folder, DatabaseFolder.Parquet, CancellationToken.None);
        await using var copy = await DatabaseFolder.CreateAsync(Path.Combine(directory.Path, CopyFile), folder, CancellationToken.None);
        await Assert.That(await SessionReader.TextAsync(copy, Read)).IsEqualTo(await SessionReader.TextAsync(source, Read));
    }

    /// <summary>The form refuses exactly the types that the database cannot write to a Parquet file.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    public async Task ParquetLimitsAreThoseOfTheDatabase()
    {
        using var directory = new TemporaryDirectory();
        await using var source = SourceFactory.CreateMemory(1);
        List<string> wrong = [];
        string[] types = [.. NativeTypes.Common, "HUGEINT[]", "MAP(VARCHAR, INTERVAL)", "STRUCT(time TIMETZ)", "STRUCT(bit INTEGER, union DECIMAL(4,1)[])", "INTEGER[3]"];
        foreach (var type in types)
        {
            _ = await source.ExecuteAsync($"CREATE TABLE one (value {type}); INSERT INTO one VALUES (NULL)", CancellationToken.None);
            var limits = await DatabaseFolder.LimitsAsync(source, CancellationToken.None);
            var problem = await FailureAsync(source, Path.Combine(directory.Path, Guid.NewGuid().ToString("N")));
            if ((limits.NotParquet.Count == 0) != (problem is null))
            {
                wrong.Add($"{type}: {problem?.Message ?? "stored"}");
            }

            _ = await source.ExecuteAsync("DROP TABLE one", CancellationToken.None);
        }

        await Assert.That(wrong).IsEmpty();
    }

    /// <summary>Only values that are written can keep a database from a format, so views and generated columns do not count.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    public async Task ViewsDoNotLimitTheFormat()
    {
        using var directory = new TemporaryDirectory();
        await using var source = SourceFactory.CreateMemory(1);
        _ = await source.ExecuteAsync(
            """
            CREATE TABLE aux (id INTEGER, large HUGEINT GENERATED ALWAYS AS (CAST(id AS HUGEINT)));
            CREATE TABLE manifest (id INTEGER, note VARCHAR);
            CREATE VIEW listed AS SELECT ['a', 'b'] AS tags, CAST(id AS HUGEINT) AS big FROM aux;
            INSERT INTO aux (id) VALUES (1);
            INSERT INTO manifest VALUES (2, 'x');
            """,
            CancellationToken.None);
        var limits = await DatabaseFolder.LimitsAsync(source, CancellationToken.None);
        await Assert.That(string.Join(',', [.. limits.NotCsv, .. limits.NotParquet])).IsEmpty();
        const string query = "SELECT a.large, m.note FROM aux a CROSS JOIN manifest m";
        var expected = await SessionReader.TextAsync(source, query);
        foreach (var format in new[] { DatabaseFolder.Json, DatabaseFolder.Csv, DatabaseFolder.Parquet })
        {
            var folder = Path.Combine(directory.Path, format);
            await Assert.That(await DatabaseFolder.ExportAsync(source, folder, format, CancellationToken.None)).IsEqualTo(Members);
            await using var copy = await DatabaseFolder.CreateAsync(Path.Combine(directory.Path, $"{format}.dbrx"), folder, CancellationToken.None);
            await Assert.That(await SessionReader.TextAsync(copy, query)).IsEqualTo(expected);
        }
    }

    /// <summary>Quoted names, combining marks and a parent folder with brackets work, and messages have the written names.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    public async Task WrittenNamesAreKept()
    {
        const string marked = "cafe\u0301";
        using var directory = new TemporaryDirectory();
        var folder = Path.Combine(directory.Path, "data [1] {a}", "names");
        await using var source = SourceFactory.CreateMemory(1);
        _ = await source.ExecuteAsync($"CREATE TABLE \"order lines\" (id INTEGER); CREATE TABLE {marked} (id INTEGER); INSERT INTO {marked} VALUES (1), (2)", CancellationToken.None);
        await Assert.That(await DatabaseFolder.ExportAsync(source, folder, DatabaseFolder.Csv, CancellationToken.None)).IsEqualTo(Members);
        await Assert.That((await DatabaseFolder.ReadAsync(folder, CancellationToken.None)).Tables).IsEquivalentTo(["order lines", marked]);
        await using var copy = await DatabaseFolder.CreateAsync(Path.Combine(directory.Path, CopyFile), folder, CancellationToken.None);
        await Assert.That(await SessionReader.TextAsync(copy, $"SELECT count(*) FROM {marked}")).IsEqualTo("2");
        await using var taken = SourceFactory.CreateMemory(1);
        _ = await taken.ExecuteAsync("CREATE TABLE \"order lines\" (id INTEGER)", CancellationToken.None);
        var error = await Assert.That(async () => await DatabaseFolder.ImportAsync(taken, folder, CancellationToken.None)).Throws<InputException>();
        await Assert.That(error!.Message).Contains("of this folder: order lines.");
    }

    /// <summary>A folder of an earlier release has tables of a schema without the statement that creates it.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    public async Task EarlierSchemasAreCreated()
    {
        using var directory = new TemporaryDirectory();
        var folder = Directory.CreateDirectory(Path.Combine(directory.Path, "old")).FullName;
        await File.WriteAllTextAsync(Path.Combine(folder, "sales\u2040t.csv"), "id\n7\n");
        await File.WriteAllTextAsync(
            Path.Combine(folder, "manifest.json"),
            """
            {"format": "ReactiveDB export", "version": 1, "data": "csv", "schema": ["CREATE TABLE sales\u2040t (id INTEGER)"],
             "tables": [{"name": "sales\u2040t", "file": "sales\u2040t.csv"}], "sequences": []}
            """);
        await using var copy = await DatabaseFolder.CreateAsync(Path.Combine(directory.Path, CopyFile), folder, CancellationToken.None);
        await Assert.That(await SessionReader.TextAsync(copy, "SELECT id FROM sales.t")).IsEqualTo("7");
    }

    /// <summary>Writes a database as Parquet files.</summary>
    /// <param name="source">Database.</param>
    /// <param name="folder">New folder.</param>
    /// <returns>Why the database cannot write it, or null.</returns>
    private static async Task<NotSupportedException?> FailureAsync(NativeSession source, string folder)
    {
        try
        {
            _ = await DatabaseFolder.ExportAsync(source, folder, DatabaseFolder.Parquet, CancellationToken.None);
            return null;
        }
        catch (NotSupportedException error)
        {
            return error;
        }
    }
}
