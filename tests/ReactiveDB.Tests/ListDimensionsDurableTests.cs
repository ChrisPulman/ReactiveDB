// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks nested list dimension queries survive journal and checkpoint recovery.</summary>
public sealed class ListDimensionsDurableTests
{
    /// <summary>The expected second dimension length.</summary>
    private const long Width = 3;

    /// <summary>The expected array rank.</summary>
    private const long Rank = 2;

    /// <summary>The stored final nested element.</summary>
    private const int Last = 6;

    /// <summary>Recovers typed nested lists first from the journal and then from a checkpoint.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DimensionsSurviveJournalAndCheckpoint()
    {
        using var root = new TransferRoot();
        var path = root.Combine("dimensions.rdb");
        var token = CancellationToken.None;
        await using (var db = await DatabaseFile.OpenAsync(path, new(), token))
        {
            _ = await db.ExecuteSqlAsync("CREATE TABLE grids (id INTEGER, g INTEGER[][])", token);
            _ = await db.ExecuteSqlAsync("INSERT INTO grids VALUES (1,[[1,NULL,3],[4,5,6]]),(2,NULL)", token);
            await CheckAsync(db);
        }

        await using (var journal = await DatabaseFile.OpenAsync(path, new(), token))
        {
            await CheckAsync(journal);
            await journal.CheckpointAsync(token);
        }

        await using var restored = await DatabaseFile.OpenAsync(path, new(), token);
        await CheckAsync(restored);
    }

    /// <summary>Checks declared nested types, dimension functions, expanded subscripts and stored null elements.</summary>
    /// <param name="db">Open durable database.</param>
    /// <returns>Assertion completion.</returns>
    private static async Task CheckAsync(DatabaseFile db)
    {
        var token = CancellationToken.None;
        var schema = await db.Current.QuerySql("DESCRIBE grids", token).ToArrayAsync();
        await Assert.That(schema[1]["column_type"]).IsEqualTo("INTEGER[][]");
        const string sql = "SELECT CAST(array_length(g,2) AS BIGINT) AS width, CAST(array_ndims(g) AS BIGINT) AS rank, "
            + "g[1][2] AS missing, g[2][3] AS last FROM grids WHERE id = 1";
        var row = await db.Current.QuerySql(sql, token).SingleAsync();
        await Assert.That(row["width"]).IsEqualTo(Width);
        await Assert.That(row["rank"]).IsEqualTo(Rank);
        await Assert.That(row["missing"]).IsNull();
        await Assert.That(row["last"]).IsEqualTo(Last);
        var positions = await db.Current.QuerySql("SELECT generate_subscripts(g,2) AS position FROM grids WHERE id = 1", token).ToArrayAsync();
        await Assert.That(positions.Length).IsEqualTo((int)Width);
        for (var index = 0; index < positions.Length; index++)
        {
            await Assert.That(positions[index]["position"]).IsEqualTo((long)index + 1);
        }

        var missing = await db.Current.QuerySql("SELECT g FROM grids WHERE id = 2", token).SingleAsync();
        await Assert.That(missing["g"]).IsNull();
    }
}
