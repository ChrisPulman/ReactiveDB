// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises searched CASE expressions in queries and aggregations.</summary>
public sealed class SqlSearchedCaseTests
{
    /// <summary>Selected identifier column.</summary>
    private const string IdColumn = "id";

    /// <summary>Grouping label column.</summary>
    private const string LabelColumn = "label";

    /// <summary>Second identifier.</summary>
    private const int Second = 2;

    /// <summary>Fourth identifier.</summary>
    private const int Fourth = 4;

    /// <summary>The number of matching rows.</summary>
    private const int TwoRows = 2;

    /// <summary>Count of even values.</summary>
    private const long EvenCount = 3L;

    /// <summary>Count of odd values.</summary>
    private const long OddCount = 2L;

    /// <summary>Checks condition precedence and unknown conditions in a projection.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task ProjectionUsesFirstTrueCondition()
    {
        const string sql = "SELECT id, CASE WHEN value IS NULL THEN 'missing' WHEN value > 1 THEN 'large' "
            + "WHEN value > 0 THEN 'positive' ELSE 'other' END AS label "
            + "FROM (VALUES (1, NULL), (2, 3), (3, 1), (4, -1)) t(id, value) ORDER BY id";
        var rows = await ReadRowsAsync(sql);
        await Assert.That(rows.Count).IsEqualTo(Fourth);
        await Assert.That(rows[0][LabelColumn]).IsEqualTo("missing");
        await Assert.That(rows[1][LabelColumn]).IsEqualTo("large");
        await Assert.That(rows[Second][LabelColumn]).IsEqualTo("positive");
        await Assert.That(rows[Fourth - 1][LabelColumn]).IsEqualTo("other");
    }

    /// <summary>Uses an omitted ELSE as null when all conditions are false or unknown.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task MissingElseReturnsNull()
    {
        const string sql = "SELECT CASE WHEN x > 1 THEN 'large' END AS label FROM (VALUES (NULL), (1)) t(x)";
        var rows = await ReadRowsAsync(sql);
        await Assert.That(rows.Count).IsEqualTo(TwoRows);
        await Assert.That(rows[0][LabelColumn]).IsNull();
        await Assert.That(rows[1][LabelColumn]).IsNull();
    }

    /// <summary>Uses a searched expression on the left side of a WHERE comparison.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task WhereFiltersWithCase()
    {
        const string sql = "SELECT id FROM (VALUES (1, NULL), (2, 3), (3, 1), (4, 5)) t(id, value) "
            + "WHERE CASE WHEN value > 2 THEN 1 ELSE 0 END = 1 ORDER BY id";
        var rows = await ReadRowsAsync(sql);
        await Assert.That(rows.Count).IsEqualTo(TwoRows);
        await Assert.That(rows[0][IdColumn]).IsEqualTo(Second);
        await Assert.That(rows[1][IdColumn]).IsEqualTo(Fourth);
    }

    /// <summary>Infers a CASE expression as a grouping key.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task GroupByAllUsesComputedCase()
    {
        const string sql = "SELECT CASE WHEN i % 2 = 0 THEN 'even' ELSE 'odd' END AS label, COUNT(*) AS n "
            + "FROM range(5) t(i) GROUP BY ALL ORDER BY label";
        var rows = await ReadRowsAsync(sql);
        await Assert.That(rows.Count).IsEqualTo(TwoRows);
        await Assert.That(rows[0][LabelColumn]).IsEqualTo("even");
        await Assert.That(rows[0]["n"]).IsEqualTo(EvenCount);
        await Assert.That(rows[1][LabelColumn]).IsEqualTo("odd");
        await Assert.That(rows[1]["n"]).IsEqualTo(OddCount);
    }

    /// <summary>Evaluates CASE for every aggregate input and for the completed group.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task AggregateArgumentAndHaving()
    {
        const decimal expected = 7M;
        const string sql = "SELECT g, SUM(CASE WHEN i > 1 THEN i ELSE 0 END) AS total "
            + "FROM (VALUES ('a', 1), ('a', 2), ('b', 3), ('b', 4)) t(g, i) GROUP BY g "
            + "HAVING CASE WHEN SUM(i) > 5 THEN 1 ELSE 0 END = 1";
        var rows = await ReadRowsAsync(sql);
        await Assert.That(rows.Count).IsEqualTo(1);
        await Assert.That(rows[0]["g"]).IsEqualTo("b");
        await Assert.That(rows[0]["total"]).IsEqualTo(expected);
    }

    /// <summary>Evaluates only the selected branch and skips later conditions.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task UnselectedBranchesAreLazy()
    {
        const string sql = "SELECT CASE WHEN TRUE THEN 7 WHEN 1 // 0 = 0 THEN 8 ELSE 1 // 0 END AS first_value, "
            + "CASE WHEN FALSE THEN 1 // 0 ELSE 9 END AS second_value";
        const int first = 7;
        const int second = 9;
        var rows = await ReadRowsAsync(sql);
        await Assert.That(rows.Count).IsEqualTo(1);
        await Assert.That(rows[0]["first_value"]).IsEqualTo(first);
        await Assert.That(rows[0]["second_value"]).IsEqualTo(second);
    }

    /// <summary>Materializes a SQL query.</summary>
    /// <param name="sql">SQL statement.</param>
    /// <returns>Query rows.</returns>
    private static async Task<List<IReadOnlyDictionary<string, object?>>> ReadRowsAsync(string sql)
    {
        var rows = new List<IReadOnlyDictionary<string, object?>>();
        await foreach (var row in new Database().Current.QuerySql(sql, CancellationToken.None))
        {
            rows.Add(row);
        }

        return rows;
    }
}
