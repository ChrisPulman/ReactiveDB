// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using Microsoft.Data.Sqlite;

namespace ReactiveDB.Tests;

/// <summary>Checks table index import against SQLite-created files.</summary>
public sealed class LiveGroupedIndexImportTests
{
    /// <summary>Selected table name.</summary>
    private const string Items = "items";

    /// <summary>Source table carrying the membership flag.</summary>
    private const string CreateItems = "CREATE TABLE items(id INTEGER PRIMARY KEY, value TEXT, active INTEGER);";

    /// <summary>Rows in each guarded fixture.</summary>
    private const long InitialRows = 2;

    /// <summary>All item identities in insertion order.</summary>
    private const string SelectItems = "SELECT id FROM items ORDER BY id";

    /// <summary>Grouped column indexes are imported with their uniqueness and explicit collation.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task GroupedColumnIndexesRetainUniqueness() => WithFileAsync(
        static command => command.CommandText = "CREATE TABLE items(id INTEGER PRIMARY KEY, region TEXT COLLATE NOCASE, code INTEGER, category TEXT);"
        + "CREATE UNIQUE INDEX ux_region_code ON items(((region) COLLATE BINARY), ((code)));"
        + "CREATE INDEX ix_category_code ON items(((category)), ((code)));"
        + "INSERT INTO items VALUES (1,'Alpha',1,'same'),(2,'alpha',1,'same'),(3,'West',2,'other');",
        static async snapshot =>
        {
            var destination = new Database();
            var result = await SqliteMigration.ImportTablesAsync(destination, snapshot, [Items], 1, CancellationToken.None);
            const long expectedRows = 3;
            await Assert.That(result.Rows).IsEqualTo(expectedRows);
            await Assert.That(await ReadAsync(destination.Current, "SELECT index_name FROM reactivedb_indexes() WHERE index_name = 'ux_region_code'")).IsEqualTo("ux_region_code");
            await Assert.That(await ReadAsync(destination.Current, "SELECT is_unique FROM reactivedb_indexes() WHERE index_name = 'ux_region_code'")).IsEqualTo("True");
            await Assert.That(await ReadAsync(destination.Current, "SELECT index_name FROM reactivedb_indexes() WHERE index_name = 'ix_category_code'")).IsEqualTo("ix_category_code");
            await Assert.That(await ReadAsync(destination.Current, "SELECT is_unique FROM reactivedb_indexes() WHERE index_name = 'ix_category_code'")).IsEqualTo("False");
            await Assert.That(await ReadAsync(destination.Current, "SELECT id FROM items WHERE category = 'same' AND code = 1 ORDER BY id")).IsEqualTo("1,2");

            var before = destination.Current;
            await Assert.That(async () => await destination.ExecuteSqlAsync("INSERT INTO items VALUES (4,'Alpha',1,'new')", CancellationToken.None)).Throws<InvalidOperationException>();
            await Assert.That(destination.Current).IsSameReferenceAs(before);
            _ = await destination.ExecuteSqlAsync("INSERT INTO items VALUES (4,'ALPHA',1,'same')", CancellationToken.None);
            await Assert.That(await ReadAsync(destination.Current, "SELECT id FROM items WHERE category = 'same' AND code = 1 ORDER BY id")).IsEqualTo("1,2,4");
            before = destination.Current;
            await Assert.That(async () => await destination.ExecuteSqlAsync("UPDATE items SET region = 'Alpha' WHERE id = 4", CancellationToken.None)).Throws<InvalidOperationException>();
            await Assert.That(destination.Current).IsSameReferenceAs(before);
        });

    /// <summary>Grouped indexes with an integer equality guard retain filtered uniqueness in strict mode.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task IntegerGuardIsImported() => WithFileAsync(
        static command => command.CommandText = $"{CreateItems}CREATE UNIQUE INDEX ix_partial ON items(((value))) WHERE active = 1;INSERT INTO items VALUES (1,'One',1),(2,'One',0);",
        static async snapshot =>
        {
            var destination = new Database();
            var result = await SqliteMigration.ImportTablesAsync(destination, snapshot, [Items], 1, SqliteIndexImportMode.RequireAll, CancellationToken.None);
            await Assert.That(result.Rows).IsEqualTo(InitialRows);
            await Assert.That(await ReadAsync(destination.Current, "SELECT index_name FROM reactivedb_indexes() WHERE index_name = 'ix_partial'")).IsEqualTo("ix_partial");
            await Assert.That(await ReadAsync(destination.Current, "SELECT sql FROM reactivedb_indexes() WHERE index_name = 'ix_partial'")).Contains("WHERE active = 1");
            await Assert.That(async () => await destination.ExecuteSqlAsync("INSERT INTO items VALUES (3,'One',1)", CancellationToken.None)).Throws<InvalidOperationException>();
            await Assert.That(async () => await destination.ExecuteSqlAsync("UPDATE items SET active = 1 WHERE id = 2", CancellationToken.None)).Throws<InvalidOperationException>();
            _ = await destination.ExecuteSqlAsync("INSERT INTO items VALUES (3,'One',0)", CancellationToken.None);
            await Assert.That(await ReadAsync(destination.Current, SelectItems)).IsEqualTo("1,2,3");
        });

    /// <summary>A real value in an integer-affinity guard column cannot be imported as an integer guard.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task RealGuardValueIsOmittedOrRejected() => WithFileAsync(
        static command => command.CommandText = $"{CreateItems}CREATE INDEX ix_partial ON items(((value))) WHERE active = 1;INSERT INTO items VALUES (1,'One',1),(2,'Two',1.5);",
        static async snapshot =>
        {
            var destination = new Database();
            var result = await SqliteMigration.ImportTablesAsync(destination, snapshot, [Items], 1, SqliteIndexImportMode.Supported, CancellationToken.None);
            await Assert.That(result.Rows).IsEqualTo(InitialRows);
            await Assert.That(await ReadAsync(destination.Current, "SELECT COUNT(*) FROM reactivedb_indexes() WHERE index_name = 'ix_partial'")).IsEqualTo("0");
            await Assert.That(await ReadAsync(destination.Current, SelectItems)).IsEqualTo("1,2");

            var strict = new Database();
            _ = await strict.ExecuteSqlAsync("CREATE TABLE existing (id INTEGER)", CancellationToken.None);
            _ = await strict.ExecuteSqlAsync("INSERT INTO existing VALUES (42)", CancellationToken.None);
            var before = strict.Current;
            await Assert.That(async () => await SqliteMigration.ImportTablesAsync(strict, snapshot, [Items], 1, SqliteIndexImportMode.RequireAll, CancellationToken.None))
                .Throws<NotSupportedException>();
            await Assert.That(strict.Current).IsSameReferenceAs(before);
            await Assert.That(strict.Current.Names).DoesNotContain(Items);
            await Assert.That(await ReadAsync(strict.Current, "SELECT id FROM existing")).IsEqualTo("42");
        });

    /// <summary>Computed indexes are omitted by default and rejected before publication in strict mode.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task UnsupportedIndexesAreOmittedOrRejected() => WithFileAsync(
        static command => command.CommandText = $"{CreateItems}CREATE INDEX ix_computed ON items(((length(value))));INSERT INTO items VALUES (1,'One',1),(2,'Two',0);",
        static async snapshot =>
        {
            var destination = new Database();
            var result = await SqliteMigration.ImportTablesAsync(destination, snapshot, [Items], 1, CancellationToken.None);
            const long expectedRows = 2;
            await Assert.That(result.Rows).IsEqualTo(expectedRows);
            const string count = "SELECT COUNT(*) FROM reactivedb_indexes() WHERE index_name = 'ix_computed'";
            await Assert.That(await ReadAsync(destination.Current, count)).IsEqualTo("0");
            await Assert.That(await ReadAsync(destination.Current, SelectItems)).IsEqualTo("1,2");

            var strict = new Database();
            _ = await strict.ExecuteSqlAsync("CREATE TABLE existing (id INTEGER)", CancellationToken.None);
            _ = await strict.ExecuteSqlAsync("INSERT INTO existing VALUES (42)", CancellationToken.None);
            var before = strict.Current;
            await Assert.That(async () => await SqliteMigration.ImportTablesAsync(strict, snapshot, [Items], 1, SqliteIndexImportMode.RequireAll, CancellationToken.None))
                .Throws<NotSupportedException>();
            await Assert.That(strict.Current).IsSameReferenceAs(before);
            await Assert.That(strict.Current.Names).DoesNotContain(Items);
            await Assert.That(await ReadAsync(strict.Current, "SELECT id FROM existing")).IsEqualTo("42");
        });

    /// <summary>Creates a provider file and opens an independent immutable snapshot.</summary>
    /// <param name="setup">SQLite fixture SQL.</param>
    /// <param name="check">Snapshot assertions.</param>
    /// <returns>Test completion.</returns>
    private static async Task WithFileAsync(Action<SqliteCommand> setup, Func<SqliteSnapshot, Task> check)
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var path = Path.Combine(directory.FullName, "source.sqlite");
            var options = new SqliteConnectionStringBuilder { DataSource = path, Pooling = false };
            await using (var connection = new SqliteConnection(options.ToString()))
            {
                await connection.OpenAsync(CancellationToken.None);
                await LiveRealFixture.ExecuteAsync(connection, setup);
            }

            await using var snapshot = await SqliteSnapshot.OpenAsync(path, CancellationToken.None);
            await check(snapshot);
        }
        finally
        {
            directory.Delete(true);
        }
    }

    /// <summary>Reads the first SQL result column as comma-separated text.</summary>
    /// <param name="snapshot">Destination snapshot.</param>
    /// <param name="sql">Query.</param>
    /// <returns>Result values.</returns>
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
