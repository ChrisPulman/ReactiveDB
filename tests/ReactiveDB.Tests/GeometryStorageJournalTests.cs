// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks durable SQL geometry mutations and journal recovery.</summary>
public sealed class GeometryStorageJournalTests
{
    /// <summary>Expected surviving rows.</summary>
    private const int RowCount = 3;

    /// <summary>Third result position.</summary>
    private const int ThirdIndex = 2;

    /// <summary>Projected WKT column.</summary>
    private const string TextColumn = "wkt";

    /// <summary>Projected identifier column.</summary>
    private const string IdColumn = "id";

    /// <summary>Persists WKT inserts, updates and deletes, while rejecting invalid writes atomically.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReplaysMutationsAndRejectsInvalidWrites()
    {
        var directory = Directory.CreateTempSubdirectory();
        var path = Path.Combine(directory.FullName, "geometry.dbrx");
        var token = CancellationToken.None;
        try
        {
            await using (var database = await DatabaseFile.OpenAsync(path, new(), token))
            {
                _ = await database.ExecuteSqlAsync("CREATE TABLE shapes (id INTEGER PRIMARY KEY, geom GEOMETRY)", token);
                _ = await database.ExecuteSqlAsync("INSERT INTO shapes VALUES (1,'POINT (1 2)'),(2,'POINT (3 4)'),(3,'LINESTRING (0 0, 1 1)'),(4,NULL)", token);
                _ = await database.ExecuteSqlAsync("UPDATE shapes SET geom = 'POINT (5 6)' WHERE id = 1", token);
                _ = await database.ExecuteSqlAsync("DELETE FROM shapes WHERE id = 2", token);

                var before = database.Current;
                var segments = Directory.GetFiles($"{path}.wal", "*.wal");
                await Assert.That(segments).IsNotEmpty();
                await Assert.That(async () => await database.ExecuteSqlAsync("INSERT INTO shapes VALUES (5,'POINT (7 8)'),(6,'not geometry')", token)).Throws<FormatException>();
                await Assert.That(database.Current).IsSameReferenceAs(before);
                await Assert.That(async () => await database.ExecuteSqlAsync("UPDATE shapes SET geom = 'POINT (bad)' WHERE id = 3", token)).Throws<FormatException>();
                await Assert.That(database.Current).IsSameReferenceAs(before);
                await Assert.That(Directory.GetFiles($"{path}.wal", "*.wal")).IsEquivalentTo(segments);
            }

            await using var recovered = await DatabaseFile.OpenAsync(path, new(), token);
            _ = await recovered.ExecuteSqlAsync("LOAD spatial", token);
            var rows = await recovered.Current.QuerySql("SELECT id, ST_AsText(geom) AS wkt FROM shapes ORDER BY id", token).ToArrayAsync();
            await Assert.That(rows.Length).IsEqualTo(RowCount);
            await Assert.That(rows[0][IdColumn]).IsEqualTo(1);
            await Assert.That(rows[0][TextColumn]).IsEqualTo("POINT (5 6)");
            await Assert.That(rows[1][IdColumn]).IsEqualTo(RowCount);
            await Assert.That(rows[1][TextColumn]).IsEqualTo("LINESTRING (0 0, 1 1)");
            const int fourthId = 4;
            await Assert.That(rows[ThirdIndex][IdColumn]).IsEqualTo(fourthId);
            await Assert.That(rows[ThirdIndex][TextColumn]).IsNull();
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }
}
