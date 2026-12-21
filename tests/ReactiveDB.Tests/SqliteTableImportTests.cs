// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.IO.Compression;
using static ReactiveDB.Tests.SqlCatalogTestHelpers;

namespace ReactiveDB.Tests;

/// <summary>Checks automatic multi-table migration of an ordinary SQLite snapshot.</summary>
public sealed class SqliteTableImportTests
{
    /// <summary>Rows per insertion batch.</summary>
    private const int BatchSize = 2;

    /// <summary>Number of populated rows across the source tables.</summary>
    private const long TotalRows = 6;

    /// <summary>Number of nonempty insertion batches across the source tables.</summary>
    private const long TotalBatches = 4;

    /// <summary>Number of rows in each populated source table.</summary>
    private const long TableRows = 3;

    /// <summary>An empty selection imports every user table, including an empty table but excluding views.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EmptySelectionImportsAllTables()
    {
        await using var stream = Fixture();
        await using var source = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        var destination = new Database();
        var result = await SqliteMigration.ImportTablesAsync(destination, source, [], BatchSize, CancellationToken.None);
        await Assert.That(result.Rows).IsEqualTo(TotalRows);
        await Assert.That(result.Batches).IsEqualTo(TotalBatches);
        await Assert.That(result.Version).IsEqualTo(1L);
        await Assert.That(result.Atomic).IsTrue();
        await Assert.That(destination.Current.Version).IsEqualTo(result.Version);
        await Assert.That(string.Join(",", destination.Current.Names.Order(StringComparer.Ordinal))).IsEqualTo("empty_values,keyed,notes");
        await Assert.That(await ReadAsync(destination.Current, "SELECT label FROM keyed ORDER BY id")).IsEqualTo("one,two,three");
        await Assert.That(await ReadAsync(destination.Current, "SELECT value FROM notes ORDER BY rank")).IsEqualTo("repeat,repeat,NULL");
        await Assert.That(await ReadAsync(destination.Current, "SELECT COUNT(*) FROM empty_values")).IsEqualTo("0");
    }

    /// <summary>An explicit subset imports only the selected table and remains writable as a keyless multiset.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SubsetImportsKeylessRowsAndSupportsWrites()
    {
        await using var stream = Fixture();
        await using var source = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        var destination = new Database();
        var result = await SqliteMigration.ImportTablesAsync(destination, source, ["notes"], BatchSize, CancellationToken.None);
        await Assert.That(result.Rows).IsEqualTo(TableRows);
        await Assert.That(result.Batches).IsEqualTo((long)BatchSize);
        await Assert.That(result.Version).IsEqualTo(1L);
        await Assert.That(result.Atomic).IsTrue();
        await Assert.That(string.Join(",", destination.Current.Names)).IsEqualTo("notes");
        await Assert.That(await ReadAsync(destination.Current, "SELECT rank FROM notes ORDER BY rank")).IsEqualTo("1,2,3");
        _ = await destination.ExecuteSqlAsync("INSERT INTO notes VALUES ('repeat', 1)", CancellationToken.None);
        var updated = await destination.ExecuteSqlAsync("UPDATE notes SET value = 'changed' WHERE rank = 1", CancellationToken.None);
        await Assert.That(updated).IsEqualTo((long)BatchSize);
        await Assert.That(await ReadAsync(destination.Current, "SELECT value FROM notes WHERE rank = 1 ORDER BY value")).IsEqualTo("changed,changed");
    }

    /// <summary>Returns a standalone SQLite image with keyed, keyless, empty and view objects.</summary>
    /// <returns>A stream over an independent snapshot.</returns>
    /// <remarks>The source has keyed rows (1,'one'), (2,'two'), (3,'three') and notes rows
    /// ('repeat',1), ('repeat',2), (NULL,3), plus an empty table and a view over notes.</remarks>
    private static MemoryStream Fixture()
    {
        const string encoded =
            "G/8HAMR/fj937n9/YglPu6iHMnsw1YQ+pp4CqVAydSHhTdRyNw8UD1uggTx+8/TzCMKAHgLNICywgCDMoXm6zRYEnaEyV0d/ti+VCJd7im+anfpFj4+hgQguZgBGADpmSo9lEsCM2Lu9dyS/9AR0Rw1axgRYD+vGGafTXB+U1bDR7KkzR/UmpTstORuQOWZo7E5xSoalN82FvhKfJGORUe8GhHFudZVy7+gyVW/1xmc00fWdrlxIuz1hyUy7QWpwWubTmx7NODc3R0oOG8CQQgDhOLO9w52LRpUD0bQ8lcnNMOmYMVXVWF0bUgPCfqN8nTnJ8WQg4k4WOCQLO/xbfJzqF+kAIOgZ9E/v9IylwywE5nqljlJGTWCqN2waSWCq2VB34Hp8AP3QGz20EV0IkLBqYoEK7g00C4kFi3/OOgBAQwc=";
        using var input = new MemoryStream(Convert.FromBase64String(encoded));
        using var compressed = new BrotliStream(input, CompressionMode.Decompress);
        var output = new MemoryStream();
        compressed.CopyTo(output);
        output.Position = 0;
        return output;
    }
}
