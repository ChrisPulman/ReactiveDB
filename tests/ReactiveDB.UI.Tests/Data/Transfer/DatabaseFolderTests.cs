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
        INSERT INTO people VALUES (1, 'Ann', ['a', 'b'], 1.50, TIMESTAMP '2026-01-02 03:04:05.123456', 7), (2, 'Bruno', NULL, NULL, NULL, NULL);
        INSERT INTO sales.orders VALUES (1, 1), (2, 2);
        """;

    /// <summary>Rows of both tables.</summary>
    private const long Rows = 4;

    /// <summary>Reads the imported tables.</summary>
    private const string All = "SELECT p.name, p.tags[2], p.amount, p.at, o.id FROM people p JOIN sales.orders o ON o.person = p.id ORDER BY o.id";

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
        await Assert.That(string.Join(',', limits.Macros)).IsEqualTo("twice");
        await Assert.That(limits.Reserved).IsEmpty();
        _ = await source.ExecuteAsync("CREATE TABLE aux (id INTEGER, name VARCHAR)", CancellationToken.None);
        await Assert.That(string.Join(',', (await DatabaseFolder.LimitsAsync(source, CancellationToken.None)).Reserved)).IsEqualTo("aux");
        _ = await source.ExecuteAsync("DROP TABLE aux", CancellationToken.None);
        await Assert.That(string.Join(',', limits.NotCsv)).IsEqualTo("people.tags (VARCHAR[])");
        await Assert.That(string.Join(',', limits.NotParquet)).IsEqualTo("people.big (HUGEINT)");

        await Assert.That(await DatabaseFolder.ExportAsync(source, folder, DatabaseFolder.Json, CancellationToken.None)).IsEqualTo(Rows);
        await Assert.That(source.WorkingFolder).IsEqualTo(working);
        await Assert.That(async () => await DatabaseFolder.ExportAsync(source, folder, DatabaseFolder.Json, CancellationToken.None)).Throws<IOException>();
        var contents = await DatabaseFolder.ReadAsync(folder, CancellationToken.None);
        await Assert.That(string.Join(',', contents.Tables)).IsEqualTo("people,sales.orders");

        var path = Path.Combine(directory.Path, "copy.dbrx");
        await using (var copy = await DatabaseFolder.CreateAsync(path, folder, CancellationToken.None))
        {
            await Assert.That(await SessionReader.TextAsync(copy, All)).IsEqualTo(await SessionReader.TextAsync(source, All));
            await Assert.That(await SessionReader.TextAsync(copy, "SELECT count(*) FROM sales.latest")).IsEqualTo("2");
            await Assert.That(async () => await DatabaseFolder.ImportAsync((NativeSession)copy, folder, CancellationToken.None)).Throws<InputException>();
        }

        File.Delete(Path.Combine(folder, "people.json"));
        await Assert.That(async () => await DatabaseFolder.CreateAsync(Path.Combine(directory.Path, "broken.dbrx"), folder, CancellationToken.None)).Throws<InputException>();
        await Assert.That(Directory.GetFileSystemEntries(directory.Path, "broken*")).IsEmpty();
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
        await using var copy = await DatabaseFolder.CreateAsync(Path.Combine(directory.Path, "copy.dbrx"), folder, CancellationToken.None);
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
