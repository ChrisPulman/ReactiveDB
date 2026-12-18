// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies typed map journal and checkpoint recovery.</summary>
public sealed class MapStorageTests
{
    /// <summary>Restores nested maps, ordering, null values and deltas.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Recovery()
    {
        var directory = Directory.CreateTempSubdirectory();
        var path = Path.Combine(directory.FullName, "maps.dbrx");
        var token = CancellationToken.None;
        try
        {
            await using (var db = await DatabaseFile.OpenAsync(path, new(), token))
            {
                _ = await db.ExecuteSqlAsync("CREATE TABLE maps (id INT PRIMARY KEY, data MAP(INT, MAP(BOOLEAN,VARCHAR)))", token);
                _ = await db.ExecuteSqlAsync("INSERT INTO maps VALUES (1, MAP([2,1],[MAP([true,false],['yes',NULL]),MAP([],[])])),(2,NULL)", token);
                _ = await db.ExecuteSqlAsync("UPDATE maps SET data = MAP([2,1],[MAP([true,false],['new',NULL]),MAP([],[])]) WHERE id = 1", token);
            }

            await using (var db = await DatabaseFile.OpenAsync(path, new(), token))
            {
                await CheckAsync(db);
                await db.CheckpointAsync(token);
            }

            await using var restored = await DatabaseFile.OpenAsync(path, new(), token);
            await CheckAsync(restored);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    /// <summary>Checks typed nested values and insertion order.</summary>
    /// <param name="db">Open file.</param>
    /// <returns>Completion.</returns>
    private static async Task CheckAsync(DatabaseFile db)
    {
        var rows = await db.Current.QuerySql("SELECT data FROM maps ORDER BY id", CancellationToken.None).ToArrayAsync();
        const int firstKey = 2;
        var map = (SqlMap)rows[0]["data"]!;
        await Assert.That(map[0].Key).IsEqualTo(firstKey);
        await Assert.That(map[1].Key).IsEqualTo(1);
        var nested = (SqlMap)map[0].Value!;
        await Assert.That((bool)nested[0].Key).IsTrue();
        await Assert.That(nested[0].Value).IsEqualTo("new");
        await Assert.That(nested[1].Value).IsNull();
        await Assert.That(((SqlMap)map[1].Value!).Count).IsEqualTo(0);
        await Assert.That(rows[1]["data"]).IsNull();
    }
}
