// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks vectorized distinct counts over nullable Boolean columns.</summary>
public sealed class BooleanDistinctTests
{
    /// <summary>Two full batches and a partial tail.</summary>
    private const int RecordCount = 4099;

    /// <summary>Checks exact distinct counts with duplicate, null and filtered values.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task NullableBooleanCounts_GlobalAndGrouped()
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE t (g INTEGER, flag BOOLEAN, k INTEGER)", CancellationToken.None);
        _ = await database.ExecuteSqlAsync(
            "INSERT INTO t VALUES (0, TRUE, 1), (0, TRUE, 0), (0, FALSE, 0), (0, NULL, 1), "
            + "(1, FALSE, 1), (1, FALSE, 1), (1, NULL, 0), (2, NULL, 1)",
            CancellationToken.None);
        const string terms = "COUNT(DISTINCT flag) AS values_seen, COUNT(DISTINCT flag) AS repeated, "
            + "COUNT(DISTINCT flag) FILTER (WHERE k = 1) AS selected, COUNT(DISTINCT flag) FILTER (WHERE k < 0) AS empty";
        var global = await SqlVectorizedFixture.AssertEquivalentAsync(database, $"SELECT {terms} FROM t", SqlVectorizedFixture.LocalAggregate);
        await Assert.That(global).IsEqualTo("values_seen=Int64:2;repeated=Int64:2;selected=Int64:2;empty=Int64:0;\n");

        var grouped = await SqlVectorizedFixture.AssertEquivalentAsync(database, $"SELECT g, {terms} FROM t GROUP BY g", SqlVectorizedFixture.LocalGrouped);
        string[] expected =
        [
            "g=Int32:0;values_seen=Int64:2;repeated=Int64:2;selected=Int64:1;empty=Int64:0;",
            "g=Int32:1;values_seen=Int64:1;repeated=Int64:1;selected=Int64:1;empty=Int64:0;",
            "g=Int32:2;values_seen=Int64:0;repeated=Int64:0;selected=Int64:0;empty=Int64:0;",
        ];
        await Assert.That(grouped.Split('\n', StringSplitOptions.RemoveEmptyEntries)).IsEquivalentTo(expected);
    }

    /// <summary>Compares direct and filtered Boolean reductions across scan boundaries.</summary>
    /// <param name="rows">Number of generated input rows.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(2048)]
    [Arguments(RecordCount)]
    public async Task NullableBooleanCounts_MatchAllExecutionModes(int rows)
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE t (g INTEGER, flag BOOLEAN, k INTEGER)", CancellationToken.None);
        var count = rows.ToString(System.Globalization.CultureInfo.InvariantCulture);
        _ = await database.ExecuteSqlAsync(
            $"INSERT INTO t SELECT i % 3, CASE WHEN i % 7 = 0 THEN NULL WHEN i % 2 = 0 THEN TRUE ELSE FALSE END, i % 5 FROM range({count}) r(i)",
            CancellationToken.None);
        (string Sql, string Plan)[] queries =
        [
            ("SELECT COUNT(DISTINCT flag) AS c FROM t", SqlVectorizedFixture.Aggregate),
            ("SELECT g, COUNT(DISTINCT flag) AS c FROM t GROUP BY g", SqlVectorizedFixture.Grouped),
            ("SELECT COUNT(DISTINCT flag) AS c FROM t WHERE k = 1", SqlVectorizedFixture.FilteredAggregate),
            ("SELECT g, COUNT(DISTINCT flag) AS c FROM t WHERE k = 1 GROUP BY g", SqlVectorizedFixture.FilteredGrouped),
            ("SELECT COUNT(DISTINCT flag) FILTER (WHERE k = 1) AS c FROM t", SqlVectorizedFixture.LocalAggregate),
            ("SELECT g, COUNT(DISTINCT flag) FILTER (WHERE k = 1) AS c FROM t GROUP BY g", SqlVectorizedFixture.LocalGrouped),
            ("SELECT COUNT(DISTINCT flag) FILTER (WHERE k = 1) AS c FROM t WHERE k > 0", SqlVectorizedFixture.FilteredLocalAggregate),
            ("SELECT g, COUNT(DISTINCT flag) FILTER (WHERE k = 1) AS c FROM t WHERE k > 0 GROUP BY g", SqlVectorizedFixture.FilteredLocalGrouped),
        ];
        foreach (var (sql, plan) in queries)
        {
            var result = await SqlVectorizedFixture.AssertEquivalentAsync(database, sql, plan);
            await Assert.That(result.StartsWith('!')).IsFalse();
        }
    }
}
