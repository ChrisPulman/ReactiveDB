// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB.Tests;

/// <summary>Checks nullable text grouping, ordinal identity and first-seen group order.</summary>
public sealed class SqlVectorizedGroupLabelsTests
{
    /// <summary>Distinct ordinal keys, including null and empty text, retain their counts and first-seen order.</summary>
    /// <param name="type">Text column type.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("VARCHAR")]
    [Arguments("TEXT")]
    public async Task TextKeysKeepOrdinalIdentityAndOrder(string type)
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync($"CREATE TABLE t (k {type}, n INTEGER)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync(
            "INSERT INTO t VALUES ('é', 1), (NULL, 1), ('', NULL), ('a', 1), ('A', 1), ('é', 1), "
            + "('A', NULL), ('é', 1), (NULL, NULL), ('é', 1), ('', 1), ('a', 1)",
            CancellationToken.None);
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(
            db,
            "SELECT k, COUNT(*) AS rows, COUNT(n) AS present FROM t GROUP BY k",
            SqlVectorizedFixture.Grouped);
        await Assert.That(result).IsEqualTo(
            "k=String:é;rows=Int64:2;present=Int64:2;\n"
            + "k=:;rows=Int64:2;present=Int64:1;\n"
            + "k=String:;rows=Int64:2;present=Int64:1;\n"
            + "k=String:a;rows=Int64:2;present=Int64:2;\n"
            + "k=String:A;rows=Int64:2;present=Int64:1;\n"
            + "k=String:é;rows=Int64:2;present=Int64:2;\n");
    }

    /// <summary>Checks empty input and repeated nullable keys spanning vector batch boundaries.</summary>
    /// <param name="rows">Number of input rows.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(2048)]
    [Arguments(5000)]
    public async Task TextGroupsMatchAcrossBatches(int rows)
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (k VARCHAR, n INTEGER)", CancellationToken.None);
        var count = rows.ToString(CultureInfo.InvariantCulture);
        _ = await db.ExecuteSqlAsync(
            $"INSERT INTO t SELECT CASE i % 6 WHEN 0 THEN NULL WHEN 1 THEN '' WHEN 2 THEN 'a' WHEN 3 THEN 'A' WHEN 4 THEN 'é' ELSE 'é' END, i % 11 FROM range({count}) r(i)",
            CancellationToken.None);
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(db, "SELECT k, COUNT(*) AS rows, SUM(n) AS total FROM t GROUP BY k", SqlVectorizedFixture.Grouped);
        await Assert.That(result.StartsWith('!')).IsFalse();
        var filtered = await SqlVectorizedFixture.AssertEquivalentAsync(db, "SELECT k, COUNT(*) AS rows FROM t WHERE n > 3 GROUP BY k", SqlVectorizedFixture.FilteredGrouped);
        await Assert.That(filtered.StartsWith('!')).IsFalse();
    }
}
