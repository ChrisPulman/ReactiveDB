// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using Microsoft.Data.Sqlite;

namespace ReactiveDB.Tests;

/// <summary>Checks import of SQLite null-guard indexes into a durable database.</summary>
public sealed class LiveNullGuardImportTests
{
    /// <summary>Null guards retain uniqueness and lookup indexes after reopening.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NullGuardIndexesSurviveDurableImport()
    {
        const int expectedIndexes = 2;
        const long expectedRows = 5;
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var sourcePath = Path.Combine(directory.FullName, "source.sqlite");
            var destinationPath = Path.Combine(directory.FullName, "destination.dbrx");
            var options = new SqliteConnectionStringBuilder { DataSource = sourcePath, Pooling = false };
            await using (var connection = new SqliteConnection(options.ToString()))
            {
                await connection.OpenAsync(CancellationToken.None);
                await LiveRealFixture.ExecuteAsync(connection, static command => command.CommandText =
                    "CREATE TABLE items(id INTEGER PRIMARY KEY, a TEXT, b INTEGER);"
                    + "CREATE UNIQUE INDEX ux_a_b ON items(a,b) WHERE (a IS NOT NULL AND b NOTNULL);"
                    + "CREATE INDEX ix_b ON items(b) WHERE b NOT NULL;"
                    + "INSERT INTO items VALUES (1,'one',1),(2,NULL,2),(3,NULL,2),(4,'empty',NULL),(5,'empty',NULL);");
            }

            await using (var source = await SqliteSnapshot.OpenAsync(sourcePath, CancellationToken.None))
            {
                var preview = await SqliteMigration.InspectIndexesAsync(source, ["items"], CancellationToken.None);
                await Assert.That(preview.Count).IsEqualTo(expectedIndexes);
                foreach (var index in preview)
                {
                    await Assert.That(index.CanRebuild).IsTrue();
                }

                await using var destination = await DatabaseFile.OpenAsync(destinationPath, new(), CancellationToken.None);
                var result = await SqliteMigration.ImportTablesAsync(destination, source, ["items"], 1, SqliteIndexImportMode.RequireAll, CancellationToken.None);
                await Assert.That(result.Rows).IsEqualTo(expectedRows);
            }

            await using var restored = await DatabaseFile.OpenAsync(destinationPath, new(), CancellationToken.None);
            await Assert.That(await ReadAsync(restored.Current, "SELECT index_name FROM reactivedb_indexes() WHERE index_name = 'ux_a_b'")).IsEqualTo("ux_a_b");
            await Assert.That(await ReadAsync(restored.Current, "SELECT index_name FROM reactivedb_indexes() WHERE index_name = 'ix_b'")).IsEqualTo("ix_b");
            _ = await restored.ExecuteSqlAsync("INSERT INTO items VALUES (6,NULL,2),(7,'empty',NULL)", CancellationToken.None);
            await Assert.That(await ReadAsync(restored.Current, "SELECT id FROM items WHERE b = 2 ORDER BY id")).IsEqualTo("2,3,6");
            _ = await restored.ExecuteSqlAsync("UPDATE items SET a = 'two' WHERE id = 2", CancellationToken.None);
            var before = restored.Current;
            await Assert.That(async () => await restored.ExecuteSqlAsync("UPDATE items SET a = 'two' WHERE id = 3", CancellationToken.None)).Throws<InvalidOperationException>();
            await Assert.That(restored.Current).IsSameReferenceAs(before);
            await Assert.That(async () => await restored.ExecuteSqlAsync("INSERT INTO items VALUES (8,'two',2)", CancellationToken.None)).Throws<InvalidOperationException>();
            _ = await restored.ExecuteSqlAsync("UPDATE items SET a = NULL WHERE id = 2", CancellationToken.None);
            _ = await restored.ExecuteSqlAsync("UPDATE items SET a = 'two' WHERE id = 3", CancellationToken.None);
            _ = await restored.ExecuteSqlAsync("DELETE FROM items WHERE id = 3", CancellationToken.None);
            _ = await restored.ExecuteSqlAsync("INSERT INTO items VALUES (8,'two',2)", CancellationToken.None);
            _ = await restored.ExecuteSqlAsync("DELETE FROM items WHERE b = 2", CancellationToken.None);
            await Assert.That(await ReadAsync(restored.Current, "SELECT id FROM items WHERE b = 2 ORDER BY id")).IsEqualTo(string.Empty);
            await Assert.That(await ReadAsync(restored.Current, "SELECT id FROM items ORDER BY id")).IsEqualTo("1,4,5,7");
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
