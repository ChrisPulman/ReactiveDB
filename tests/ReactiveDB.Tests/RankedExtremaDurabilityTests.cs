// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks durable CTAS results from ranked extrema.</summary>
public sealed class RankedExtremaDurabilityTests
{
    /// <summary>Expected second ranked value.</summary>
    private const long Three = 3L;

    /// <summary>Expected maximum value.</summary>
    private const long Four = 4L;

    /// <summary>Ranked values retain their declared element type.</summary>
    private const string ListType = "BIGINT[]";

    /// <summary>First lower-ranked result column.</summary>
    private const string LowFirst = "l1";

    /// <summary>First upper-ranked result column.</summary>
    private const string HighFirst = "h1";

    /// <summary>Preserves ordered ranked lists and null groups through journal and checkpoint recovery.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CtasSurvivesJournalAndCheckpoint()
    {
        using var root = new TransferRoot();
        var path = root.Combine("ranked.dbrx");
        var token = CancellationToken.None;
        await using (var file = await DatabaseFile.OpenAsync(path, new(), token))
        {
            _ = await file.ExecuteSqlAsync("CREATE TABLE samples (g VARCHAR, v BIGINT)", token);
            _ = await file.ExecuteSqlAsync("INSERT INTO samples VALUES ('a',4),('a',1),('a',1),('a',3),('a',NULL),('b',NULL)", token);
            _ = await file.ExecuteSqlAsync("CREATE TABLE extrema AS SELECT g, min(v,3) AS low, max(v,3) AS high FROM samples GROUP BY g", token);
            await CheckExtremaAsync(file.Current);
        }

        await using (var replayed = await DatabaseFile.OpenAsync(path, new(), token))
        {
            await CheckExtremaAsync(replayed.Current);
            await replayed.CheckpointAsync(token);
            _ = await replayed.ExecuteSqlAsync("CREATE TABLE later AS SELECT min(v,2) AS low, max(v,2) AS high FROM samples WHERE g = 'a'", token);
            await CheckLaterAsync(replayed.Current);
        }

        await using (var replayed = await DatabaseFile.OpenAsync(path, new(), token))
        {
            await CheckExtremaAsync(replayed.Current);
            await CheckLaterAsync(replayed.Current);
            await replayed.CheckpointAsync(token);
        }

        await using var restored = await DatabaseFile.OpenAsync(path, new(), token);
        await CheckExtremaAsync(restored.Current);
        await CheckLaterAsync(restored.Current);
    }

    /// <summary>Checks grouped sorted lists, null group and persisted declarations.</summary>
    /// <param name="snapshot">Database snapshot.</param>
    /// <returns>Test completion.</returns>
    private static async Task CheckExtremaAsync(DatabaseSnapshot snapshot)
    {
        var token = CancellationToken.None;
        await CheckTypeAsync(snapshot, "extrema");
        const string sql = "SELECT g, low[1] AS l1, low[2] AS l2, low[3] AS l3, high[1] AS h1, high[2] AS h2, high[3] AS h3 FROM extrema ORDER BY g";
        var rows = await snapshot.QuerySql(sql, token).ToArrayAsync();
        const int groups = 2;
        await Assert.That(rows.Length).IsEqualTo(groups);
        await Assert.That(rows[0]["g"]).IsEqualTo("a");
        await Assert.That(rows[0][LowFirst]).IsEqualTo(1L);
        await Assert.That(rows[0]["l2"]).IsEqualTo(1L);
        await Assert.That(rows[0]["l3"]).IsEqualTo(Three);
        await Assert.That(rows[0][HighFirst]).IsEqualTo(Four);
        await Assert.That(rows[0]["h2"]).IsEqualTo(Three);
        await Assert.That(rows[0]["h3"]).IsEqualTo(1L);
        await Assert.That(rows[1]["g"]).IsEqualTo("b");
        await Assert.That(rows[1][LowFirst]).IsNull();
        await Assert.That(rows[1][HighFirst]).IsNull();
    }

    /// <summary>Checks a second ranked CTAS written after the checkpoint.</summary>
    /// <param name="snapshot">Database snapshot.</param>
    /// <returns>Test completion.</returns>
    private static async Task CheckLaterAsync(DatabaseSnapshot snapshot)
    {
        await CheckTypeAsync(snapshot, "later");
        const string sql = "SELECT low[1] AS l1, low[2] AS l2, high[1] AS h1, high[2] AS h2 FROM later";
        var row = await snapshot.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row[LowFirst]).IsEqualTo(1L);
        await Assert.That(row["l2"]).IsEqualTo(1L);
        await Assert.That(row[HighFirst]).IsEqualTo(Four);
        await Assert.That(row["h2"]).IsEqualTo(Three);
    }

    /// <summary>Checks both stored list declarations.</summary>
    /// <param name="snapshot">Database snapshot.</param>
    /// <param name="table">Table name.</param>
    /// <returns>Test completion.</returns>
    private static async Task CheckTypeAsync(DatabaseSnapshot snapshot, string table)
    {
        var types = await snapshot.QuerySql($"SELECT type FROM pragma_table_info('{table}') WHERE name IN ('low','high')", CancellationToken.None).ToArrayAsync();
        const int columns = 2;
        await Assert.That(types.Length).IsEqualTo(columns);
        foreach (var row in types)
        {
            await Assert.That(row["type"]).IsEqualTo(ListType);
        }
    }
}
