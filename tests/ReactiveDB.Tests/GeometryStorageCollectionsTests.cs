// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks durable geometry values inside SQL collections.</summary>
public sealed class GeometryStorageCollectionsTests
{
    /// <summary>Spatial extension activation for each database instance.</summary>
    private const string Load = "LOAD spatial";

    /// <summary>First projected result.</summary>
    private const string First = "a";

    /// <summary>Second projected result.</summary>
    private const string Second = "b";

    /// <summary>Third projected result.</summary>
    private const string Third = "c";

    /// <summary>Writes nested WKT and geometry values, replays the journal, and reopens the checkpoint.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task GeometryCollections_ConvertAndSurviveRecovery()
    {
        using var root = new TransferRoot();
        var path = root.Combine("geometry.dbrx");
        var token = CancellationToken.None;
        await using (var database = await DatabaseFile.OpenAsync(path, new(), token))
        {
            _ = await database.ExecuteSqlAsync(Load, token);
            _ = await database.ExecuteSqlAsync("CREATE TABLE shapes (id INTEGER, items GEOMETRY[], details STRUCT(g GEOMETRY, more GEOMETRY[]))", token);
            await database.CheckpointAsync(token);
            _ = await database.ExecuteSqlAsync(
                "INSERT INTO shapes VALUES "
                + "(1, ['POINT (1 2)', NULL], STRUCT_PACK(g := 'POINT (3 4)', more := ['POINT (5 6)', NULL])), "
                + "(2, NULL, STRUCT_PACK(g := NULL, more := NULL)), "
                + "(3, [NULL, CAST('POINT (9 10)' AS GEOMETRY)], NULL)", token);
            await VerifyAsync(database.Current);
        }

        await using (var replayed = await DatabaseFile.OpenAsync(path, new(), token))
        {
            _ = await replayed.ExecuteSqlAsync(Load, token);
            await VerifyAsync(replayed.Current);
            await replayed.CheckpointAsync(token);
        }

        await using var restored = await DatabaseFile.OpenAsync(path, new(), token);
        _ = await restored.ExecuteSqlAsync(Load, token);
        await VerifyAsync(restored.Current);
    }

    /// <summary>Reads nested shapes and nulls through the SQL spatial functions.</summary>
    /// <param name="snapshot">Database state to inspect.</param>
    /// <returns>Test completion.</returns>
    private static async Task VerifyAsync(DatabaseSnapshot snapshot)
    {
        const string first = "SELECT ST_AsText(items[1]) AS a, ST_AsText(items[2]) AS b, "
            + "ST_AsText(details['g']) AS c, ST_AsText(details['more'][1]) AS d, "
            + "ST_AsText(details['more'][2]) AS e FROM shapes WHERE id = 1";
        var row = await snapshot.QuerySql(first, CancellationToken.None).SingleAsync();
        await Assert.That(row[First]).IsEqualTo("POINT (1 2)");
        await Assert.That(row[Second]).IsNull();
        await Assert.That(row[Third]).IsEqualTo("POINT (3 4)");
        await Assert.That(row["d"]).IsEqualTo("POINT (5 6)");
        await Assert.That(row["e"]).IsNull();
        const string nulls = "SELECT items AS a, details['g'] AS b, details['more'] AS c FROM shapes WHERE id = 2";
        var empty = await snapshot.QuerySql(nulls, CancellationToken.None).SingleAsync();
        await Assert.That(empty[First]).IsNull();
        await Assert.That(empty[Second]).IsNull();
        await Assert.That(empty[Third]).IsNull();
        const string last = "SELECT ST_AsText(items[1]) AS a, ST_AsText(items[2]) AS b, details AS c FROM shapes WHERE id = 3";
        var final = await snapshot.QuerySql(last, CancellationToken.None).SingleAsync();
        await Assert.That(final[First]).IsNull();
        await Assert.That(final[Second]).IsEqualTo("POINT (9 10)");
        await Assert.That(final[Third]).IsNull();
    }
}
