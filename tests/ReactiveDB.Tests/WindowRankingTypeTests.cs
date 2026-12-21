// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks CTAS types and values for window ranking functions.</summary>
public sealed class WindowRankingTypeTests
{
    /// <summary>Ranking projections interleaved with ordinary source columns.</summary>
    private const string Projection = "SELECT id, row_number() OVER (ORDER BY score, id) AS rn, label, "
        + "dense_rank() OVER (ORDER BY score) AS dr, rank() OVER (ORDER BY score) AS rnk, "
        + "ntile(2) OVER (ORDER BY score, id) AS tile, percent_rank() OVER (ORDER BY score) AS pr, "
        + "cume_dist() OVER (ORDER BY score) AS cd, score FROM source";

    /// <summary>CTAS retains ranking and source types for populated and empty inputs.</summary>
    /// <param name="empty">Whether the query filters out all source rows.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task MaterializedRankingTypes(bool empty)
    {
        var database = new Database();
        var token = CancellationToken.None;
        _ = await database.ExecuteSqlAsync("CREATE TABLE source (id INTEGER, label VARCHAR, score INTEGER)", token);
        _ = await database.ExecuteSqlAsync("INSERT INTO source VALUES (1, 'a', 1), (2, 'b', 2), (3, 'c', 2), (4, 'd', 3)", token);
        var filter = empty ? " WHERE FALSE" : string.Empty;
        _ = await database.ExecuteSqlAsync($"CREATE TABLE ranked AS {Projection}{filter}", token);
        var schema = await database.Current.QuerySql("DESCRIBE ranked", token).ToArrayAsync();
        const string bigInt = "BIGINT";
        (string Name, string Type)[] expected =
        [
            ("id", "INTEGER"), ("rn", bigInt), ("label", "VARCHAR"), ("dr", bigInt), ("rnk", bigInt),
            ("tile", bigInt), ("pr", "DOUBLE"), ("cd", "DOUBLE"), ("score", "INTEGER"),
        ];
        await Assert.That(schema.Length).IsEqualTo(expected.Length);
        for (var index = 0; index < expected.Length; index++)
        {
            await Assert.That(schema[index]["column_name"]).IsEqualTo(expected[index].Name);
            await Assert.That(schema[index]["column_type"]).IsEqualTo(expected[index].Type);
        }

        var rows = await database.Current.QuerySql("SELECT * FROM ranked ORDER BY id", token).ToArrayAsync();
        if (empty)
        {
            await Assert.That(rows.Length).IsEqualTo(0);
            return;
        }

        await AssertRowsAsync(rows);
    }

    /// <summary>Checks ranks, peer distributions, bucket sizes and preserved source values.</summary>
    /// <param name="rows">Rows in source identifier order.</param>
    /// <returns>Test completion.</returns>
    private static async Task AssertRowsAsync(IReadOnlyDictionary<string, object?>[] rows)
    {
        const double quarter = 0.25;
        const double threeQuarters = 0.75;
        const int two = 2;
        const int three = 3;
        const int four = 4;
        const double third = 1D / three;
        long[] rowNumbers = [1, two, three, four];
        long[] denseRanks = [1, two, two, three];
        long[] ranks = [1, two, two, four];
        long[] tiles = [1, 1, two, two];
        double[] percentRanks = [0D, third, third, 1D];
        double[] cumulative = [quarter, threeQuarters, threeQuarters, 1D];
        int[] scores = [1, two, two, three];
        string[] labels = ["a", "b", "c", "d"];
        await Assert.That(rows.Length).IsEqualTo(rowNumbers.Length);
        for (var index = 0; index < rows.Length; index++)
        {
            await Assert.That(rows[index]["id"]).IsEqualTo(index + 1);
            await Assert.That(rows[index]["label"]).IsEqualTo(labels[index]);
            await Assert.That(rows[index]["score"]).IsEqualTo(scores[index]);
            await Assert.That(rows[index]["rn"]).IsEqualTo(rowNumbers[index]);
            await Assert.That(rows[index]["dr"]).IsEqualTo(denseRanks[index]);
            await Assert.That(rows[index]["rnk"]).IsEqualTo(ranks[index]);
            await Assert.That(rows[index]["tile"]).IsEqualTo(tiles[index]);
            await Assert.That(rows[index]["pr"]).IsEqualTo(percentRanks[index]);
            await Assert.That(rows[index]["cd"]).IsEqualTo(cumulative[index]);
        }
    }
}
