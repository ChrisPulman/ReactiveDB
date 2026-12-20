// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks grouping by multiple mixed direct columns.</summary>
public sealed class SqlVectorizedMixedKeysTests
{
    /// <summary>Separates ambiguous text pairs and nullable integer and bigint keys even when projections are reordered.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MixedKeysPreserveBoundariesAndNulls()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (s1 VARCHAR, s2 TEXT, k INTEGER, b BIGINT, v INTEGER)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync(
            "INSERT INTO t VALUES ('ab', 'c', 1, 1, 1), ('ab', 'c', 1, 1, 2), "
            + "('a', 'bc', 1, 1, 3), ('a', 'bc', 1, 1, 4), ('a', 'bc', 1, 1, 5), "
            + "(NULL, '', 1, 1, 6), (NULL, '', 1, 1, 7), ('', NULL, 1, 1, 8), "
            + "('', '', NULL, 1, 9), ('', '', 0, NULL, 10), ('', '', 0, 0, 11), ('', '', 0, 4294967296, 12)",
            CancellationToken.None);

        var result = await SqlVectorizedFixture.AssertEquivalentAsync(
            db,
            "SELECT b, s2, COUNT(*) AS c, s1, k, SUM(v) AS total, COUNT(DISTINCT v) AS distinct_values FROM t GROUP BY s1, k, s2, b",
            SqlVectorizedFixture.Grouped);
        await Assert.That(result.StartsWith('!')).IsFalse();
        const int ExpectedGroups = 8;
        const int ExpectedPairs = 2;
        const int ExpectedSingles = 5;
        var lines = result.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        var triples = 0;
        var pairs = 0;
        var singles = 0;
        foreach (var line in lines)
        {
            if (line.Contains("c=Int64:3;", StringComparison.Ordinal))
            {
                triples++;
            }
            else if (line.Contains("c=Int64:2;", StringComparison.Ordinal))
            {
                pairs++;
            }
            else if (line.Contains("c=Int64:1;", StringComparison.Ordinal))
            {
                singles++;
            }
        }

        await Assert.That(lines.Length).IsEqualTo(ExpectedGroups);
        await Assert.That(triples).IsEqualTo(1);
        await Assert.That(pairs).IsEqualTo(ExpectedPairs);
        await Assert.That(singles).IsEqualTo(ExpectedSingles);

        var filtered = await SqlVectorizedFixture.AssertEquivalentAsync(
            db,
            "SELECT b, COUNT(*) AS c, k, s1 FROM t WHERE v > 5 GROUP BY s1, k, b",
            SqlVectorizedFixture.FilteredGrouped);
        await Assert.That(filtered.StartsWith('!')).IsFalse();
    }
}
