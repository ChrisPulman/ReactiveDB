// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Runtime.CompilerServices;
using Microsoft.Data.Sqlite;

namespace ReactiveDB.Tests;

/// <summary>Compares migrated case expression index enforcement with SQLite.</summary>
public sealed class LiveCaseIndexMigrationTests
{
    /// <summary>Promotes an excluded row into the partial index.</summary>
    private const string ActivateThird = "UPDATE items SET retired=NULL WHERE id=3";

    /// <summary>Lowercase unique keys retain ASCII case folding, nulls and update enforcement.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task LowerIndexMatchesProvider() => WithFileAsync(
        static command => command.CommandText =
            "CREATE TABLE items(id INTEGER PRIMARY KEY, name TEXT);"
            + "CREATE UNIQUE INDEX ux_case ON items(lower(name));"
            + "INSERT INTO items VALUES(1,'Alpha'),(2,'Ä'),(3,'ä'),(4,NULL),(5,NULL),(6,'Beta');",
        static async (provider, destination) =>
        {
            await CompareAsync(
                provider,
                destination.Current,
                static command => command.CommandText = "SELECT lower(name) FROM items ORDER BY id",
                "SELECT SQLITE_LOWER(name) FROM items ORDER BY id");
            await RejectAsync(
                provider,
                destination,
                static command => command.CommandText = "INSERT INTO items VALUES(7,'ALPHA')",
                "INSERT INTO items VALUES(7,'ALPHA')");
            await RejectAsync(
                provider,
                destination,
                static command => command.CommandText = "UPDATE items SET name='aLPHa' WHERE id=6",
                "UPDATE items SET name='aLPHa' WHERE id=6");
            await LiveRealFixture.ExecuteAsync(provider, static command => command.CommandText = "UPDATE items SET name='Gamma' WHERE id=1;INSERT INTO items VALUES(7,'ALPHA'),(8,NULL)");
            _ = await destination.ExecuteSqlAsync("UPDATE items SET name='Gamma' WHERE id=1", CancellationToken.None);
            _ = await destination.ExecuteSqlAsync("INSERT INTO items VALUES(7,'ALPHA'),(8,NULL)", CancellationToken.None);
            await CompareAsync(
                provider,
                destination.Current,
                static command => command.CommandText = "SELECT id FROM items WHERE lower(name)='alpha' ORDER BY id",
                "SELECT id FROM items WHERE SQLITE_LOWER(name)='alpha' ORDER BY id");
            await CompareAsync(
                provider,
                destination.Current,
                static command => command.CommandText = "SELECT lower(name) FROM items ORDER BY id",
                "SELECT SQLITE_LOWER(name) FROM items ORDER BY id");
        });

    /// <summary>Composite uppercase keys retain nullable membership and partial update enforcement.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task UpperCompositePartialIndexMatchesProvider() => WithFileAsync(
        static command => command.CommandText =
            "CREATE TABLE items(id INTEGER PRIMARY KEY, name TEXT, region INTEGER, retired INTEGER);"
            + "CREATE UNIQUE INDEX ux_case ON items(upper(name),region) WHERE retired IS NULL;"
            + "INSERT INTO items VALUES(1,'Alpha',1,NULL),(2,'alpha',2,NULL),(3,'ALPHA',1,1),"
            + "(4,'Ä',1,NULL),(5,'ä',1,NULL),(6,NULL,1,NULL),(7,NULL,1,NULL),(8,'alpha',NULL,NULL);",
        static async (provider, destination) =>
        {
            await CompareAsync(
                provider,
                destination.Current,
                static command => command.CommandText = "SELECT upper(name) FROM items ORDER BY id",
                "SELECT SQLITE_UPPER(name) FROM items ORDER BY id");
            await RejectAsync(
                provider,
                destination,
                static command => command.CommandText = "INSERT INTO items VALUES(9,'aLpHa',1,NULL)",
                "INSERT INTO items VALUES(9,'aLpHa',1,NULL)");
            await RejectAsync(
                provider,
                destination,
                static command => command.CommandText = ActivateThird,
                ActivateThird);
            await RejectAsync(
                provider,
                destination,
                static command => command.CommandText = "UPDATE items SET region=1 WHERE id=2",
                "UPDATE items SET region=1 WHERE id=2");
            await LiveRealFixture.ExecuteAsync(provider, static command => command.CommandText =
                $"UPDATE items SET retired=1 WHERE id=1;{ActivateThird};INSERT INTO items VALUES(9,'AlPhA',NULL,NULL)");
            _ = await destination.ExecuteSqlAsync("UPDATE items SET retired=1 WHERE id=1", CancellationToken.None);
            _ = await destination.ExecuteSqlAsync(ActivateThird, CancellationToken.None);
            _ = await destination.ExecuteSqlAsync("INSERT INTO items VALUES(9,'AlPhA',NULL,NULL)", CancellationToken.None);
            await CompareAsync(
                provider,
                destination.Current,
                static command => command.CommandText = "SELECT id FROM items WHERE upper(name)='ALPHA' AND region=1 AND retired IS NULL ORDER BY id",
                "SELECT id FROM items WHERE SQLITE_UPPER(name)='ALPHA' AND region=1 AND retired IS NULL ORDER BY id");
            await CompareAsync(
                provider,
                destination.Current,
                static command => command.CommandText = "SELECT upper(name) FROM items ORDER BY id",
                "SELECT SQLITE_UPPER(name) FROM items ORDER BY id");
        });

    /// <summary>SQLite trims ASCII spaces at the selected ends while retaining nonbreaking spaces.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task TrimIndexMatchesProvider() => WithFileAsync(
        static command => command.CommandText =
            "CREATE TABLE items(id INTEGER PRIMARY KEY, name TEXT);"
            + "CREATE UNIQUE INDEX ux_case ON items(trim(name),ltrim(name),rtrim(name));"
            + "INSERT INTO items VALUES(1,'A'),(2,' A'),(3,'A '),(4,'\u00A0A'),(5,NULL),(6,NULL);",
        static async (provider, destination) =>
        {
            await CompareAsync(
                provider,
                destination.Current,
                static command => command.CommandText = "SELECT id FROM items WHERE trim(name)='A' AND ltrim(name)='A' AND rtrim(name)=' A' ORDER BY id",
                "SELECT id FROM items WHERE SQLITE_TRIM(name)='A' AND SQLITE_LTRIM(name)='A' AND SQLITE_RTRIM(name)=' A' ORDER BY id");
            await RejectAsync(
                provider,
                destination,
                static command => command.CommandText = "UPDATE items SET name='A' WHERE id=2",
                "UPDATE items SET name='A' WHERE id=2");
        });

    /// <summary>Imports a real provider file with every declared index required.</summary>
    /// <param name="setup">Constant provider setup.</param>
    /// <param name="check">Differential assertions.</param>
    /// <returns>Test completion.</returns>
    private static async Task WithFileAsync(Action<SqliteCommand> setup, Func<SqliteConnection, Database, Task> check)
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var path = Path.Combine(directory.FullName, "source.sqlite");
            var options = new SqliteConnectionStringBuilder { DataSource = path, Pooling = false };
            await using var provider = new SqliteConnection(options.ToString());
            await provider.OpenAsync(CancellationToken.None);
            await LiveRealFixture.ExecuteAsync(provider, setup);
            await provider.CloseAsync();
            var destination = new Database();
            await using (var snapshot = await SqliteSnapshot.OpenAsync(path, CancellationToken.None))
            {
                var indexes = await SqliteMigration.InspectIndexesAsync(snapshot, ["items"], CancellationToken.None);
                await Assert.That(indexes.Count).IsEqualTo(1);
                await Assert.That(indexes[0].CanRebuild).IsTrue();
                _ = await SqliteMigration.ImportTablesAsync(destination, snapshot, ["items"], 1, SqliteIndexImportMode.RequireAll, CancellationToken.None);
            }

            await Assert.That(await ReadAsync(destination.Current, "SELECT index_name FROM reactivedb_indexes() WHERE index_name='ux_case'")).IsEqualTo("ux_case");
            await Assert.That(await ReadAsync(destination.Current, "SELECT sql FROM reactivedb_indexes() WHERE index_name='ux_case'")).Contains("SQLITE_");
            await provider.OpenAsync(CancellationToken.None);
            await check(provider, destination);
        }
        finally
        {
            directory.Delete(true);
        }
    }

    /// <summary>Checks provider and destination reject a duplicate without publishing a snapshot.</summary>
    /// <param name="provider">Reference provider.</param>
    /// <param name="destination">Imported database.</param>
    /// <param name="configure">Constant provider operation.</param>
    /// <param name="sql">Destination operation.</param>
    /// <returns>Test completion.</returns>
    private static async Task RejectAsync(SqliteConnection provider, Database destination, Action<SqliteCommand> configure, string sql)
    {
        await Assert.That(async () => await LiveRealFixture.ExecuteAsync(provider, configure)).Throws<SqliteException>();
        var before = destination.Current;
        await Assert.That(async () => await destination.ExecuteSqlAsync(sql, CancellationToken.None)).Throws<InvalidOperationException>();
        await Assert.That(destination.Current).IsSameReferenceAs(before);
    }

    /// <summary>Compares an ordered provider column with its mapped destination expression.</summary>
    /// <param name="provider">Reference provider.</param>
    /// <param name="snapshot">Imported snapshot.</param>
    /// <param name="configure">Constant provider query.</param>
    /// <param name="sql">Mapped destination query.</param>
    /// <returns>Test completion.</returns>
    private static async Task CompareAsync(SqliteConnection provider, DatabaseSnapshot snapshot, Action<SqliteCommand> configure, string sql)
    {
        await using var command = provider.CreateCommand();
        configure(command);
        await using var reader = await command.ExecuteReaderAsync(CancellationToken.None);
        var values = new List<string>();
        while (await reader.ReadAsync(CancellationToken.None))
        {
            values.Add(await reader.IsDBNullAsync(0, CancellationToken.None) ? "NULL" : Convert.ToString(reader.GetValue(0), CultureInfo.InvariantCulture)!);
        }

        await Assert.That(await ReadAsync(snapshot, sql)).IsEqualTo(string.Join(',', values));
    }

    /// <summary>Reads the first column in query order.</summary>
    /// <param name="snapshot">Destination snapshot.</param>
    /// <param name="sql">Query.</param>
    /// <returns>Comma-separated values.</returns>
    private static async Task<string> ReadAsync(DatabaseSnapshot snapshot, string sql)
    {
        var values = new List<string>();
        await foreach (var row in snapshot.QuerySql(sql, CancellationToken.None))
        {
            using var first = row.Values.GetEnumerator();
            _ = first.MoveNext();
            values.Add(first.Current is { } value ? Convert.ToString(value, CultureInfo.InvariantCulture)! : "NULL");
        }

        return string.Join(',', values);
    }
}
