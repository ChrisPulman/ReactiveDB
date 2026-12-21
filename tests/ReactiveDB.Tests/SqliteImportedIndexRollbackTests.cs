// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.IO.Compression;

namespace ReactiveDB.Tests;

/// <summary>Checks atomic import failure for an inconsistent unique index.</summary>
public sealed class SqliteImportedIndexRollbackTests
{
    /// <summary>Existing destination value.</summary>
    private const int ExistingValue = 42;

    /// <summary>Table imported before the malformed table.</summary>
    private const string FirstTable = "first_table";

    /// <summary>Table containing duplicate indexed values.</summary>
    private const string BadTable = "bad";

    /// <summary>Source table selection.</summary>
    private static readonly string[] Tables = [FirstTable, BadTable];

    /// <summary>Duplicate values cannot satisfy a catalog index claiming uniqueness, and no table is published.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task UniqueIndexFailureDoesNotPublish()
    {
        await using var data = new MemoryStream(Fixture());
        await using var source = await SqliteSnapshot.OpenAsync(data, true, CancellationToken.None);
        var index = await source.ReadSchemaAsync(CancellationToken.None).FirstAsync(static entry => entry.Name == "bad_value_idx");
        await Assert.That(index.Sql).IsEqualTo("CREATE UNIQUE INDEX bad_value_idx ON bad(value)");
        var sourceRows = await source.ReadNamedRowsAsync(BadTable, CancellationToken.None).ToArrayAsync();
        const int duplicateCount = 2;
        await Assert.That(sourceRows.Length).IsEqualTo(duplicateCount);
        await Assert.That(sourceRows[0]["value"]).IsEqualTo("duplicate");
        await Assert.That(sourceRows[1]["value"]).IsEqualTo("duplicate");

        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE existing (id INTEGER)", CancellationToken.None);
        _ = await database.ExecuteSqlAsync("INSERT INTO existing VALUES (42)", CancellationToken.None);
        var before = database.Current;
        await Assert.That(async () => await SqliteMigration.ImportTablesAsync(database, source, Tables, 1, CancellationToken.None))
            .Throws<InvalidOperationException>();
        await Assert.That(database.Current).IsSameReferenceAs(before);
        await Assert.That(database.Current.Names).DoesNotContain(FirstTable);
        await Assert.That(database.Current.Names).DoesNotContain(BadTable);
        var row = await database.Current.QuerySql("SELECT id FROM existing", CancellationToken.None).SingleAsync();
        await Assert.That(row["id"]).IsEqualTo(ExistingValue);
    }

    /// <summary>Returns a SQLite image with a falsified unique-index definition.</summary>
    /// <returns>Independent image bytes.</returns>
    /// <remarks>The image was created with 512-byte pages and a nonunique index over duplicate rows; its catalog SQL was then changed to declare that index unique.</remarks>
    private static byte[] Fixture()
    {
        const string image = "G/8HAMT/b79277wVTRr/W3HwRtJBTIfFtVRSpwRK27OhQNx1h3g8CJzgcDh9QXItjyQqDgOQAvEAMIzSU/mcEk31cvhs65YXZ86fTrRx+3B9+KT9MCAxqAogAMCHyAlWSPiXHUDX928cgLAb/OEXu2GNaQlkygle/safjw7d/qtgt+6fu7ejQ+cbWbJDK1ZX5yYXV61Ozo3aDSVGOj+nR4euAvarAyaQSSS4e6DXHh26o0MnMrIyNDxj6cNzp5NzK3bcLnWo1kRX7MZKdYyBTD7P1f7KxvnD49N+mRo9z/O6V9VqHADZBttI70ihYTAOwLAJ/rE5A0HcCD2zA2iMEvYQivgR2QL/2TIExMUjmJh4YQ==";
        using var compressed = new MemoryStream(Convert.FromBase64String(image));
        using var brotli = new BrotliStream(compressed, CompressionMode.Decompress);
        using var result = new MemoryStream();
        brotli.CopyTo(result);
        return result.ToArray();
    }
}
