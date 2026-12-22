// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks tiny DOUBLE values across row and vectorized SQL scans.</summary>
public sealed class VectorMetricTinyScanTests
{
    /// <summary>Small nonzero double value.</summary>
    private const double Tiny = 1e-300;

    /// <summary>Twice the small double value.</summary>
    private const double TwiceTiny = 2e-300;

    /// <summary>Number of distinct groups including null.</summary>
    private const int GroupCount = 5;

    /// <summary>Number of distinct non-null values.</summary>
    private const long DistinctCount = 4;

    /// <summary>Number of repeated tiny values.</summary>
    private const long RepeatedCount = 2;

    /// <summary>Rendered plan for filtered direct projection.</summary>
    private const string FilterPlan = "scan, filter, projection";

    /// <summary>First-seen grouping keys in source order.</summary>
    private static readonly object?[] GroupKeys = [Tiny, TwiceTiny, 0D, -Tiny, null];

    /// <summary>Preserves tiny extrema and counts each non-null floating value distinctly.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task TinyValues_ExtremaAndDistinct_AgreeAcrossPaths()
    {
        var database = await CreateAsync();
        const string sql = "SELECT MIN(d) AS low, MAX(d) AS high, COUNT(DISTINCT d) AS n FROM t";
        var rendered = await SqlVectorizedFixture.AssertEquivalentAsync(database, sql, SqlVectorizedFixture.Aggregate);
        await Assert.That(rendered.StartsWith('!')).IsFalse();
        var row = await database.Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["low"]).IsEqualTo(-Tiny);
        await Assert.That(row["high"]).IsEqualTo(TwiceTiny);
        await Assert.That(row["n"]).IsEqualTo(DistinctCount);
    }

    /// <summary>Separates positive, negative, zero and null keys while merging equal values.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task TinyValues_Grouping_PreservesKeys()
    {
        var database = await CreateAsync();
        const string sql = "SELECT d, COUNT(*) AS n FROM t GROUP BY d";
        var rendered = await SqlVectorizedFixture.AssertEquivalentAsync(database, sql, SqlVectorizedFixture.Grouped);
        await Assert.That(rendered.StartsWith('!')).IsFalse();
        var rows = await database.Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(GroupCount);
        for (var index = 0; index < rows.Length; index++)
        {
            await Assert.That(rows[index]["d"]).IsEqualTo(GroupKeys[index]);
            await Assert.That(rows[index]["n"]).IsEqualTo(index == 0 ? RepeatedCount : 1L);
        }
    }

    /// <summary>Distinguishes tiny nonzero membership from zero and SQL null.</summary>
    /// <param name="predicate">Membership condition.</param>
    /// <param name="expected">Matching row identifiers in input order.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("d IN (1e-300, 2e-300)", "id=Int32:0;\nid=Int32:1;\nid=Int32:5;\n")]
    [Arguments("d NOT IN (1e-300, 2e-300)", "id=Int32:2;\nid=Int32:3;\n")]
    [Arguments("d IN (0e0, -1e-300)", "id=Int32:2;\nid=Int32:3;\n")]
    [Arguments("d IN (1e-300, NULL)", "id=Int32:0;\nid=Int32:5;\n")]
    public async Task TinyValues_Membership_IsExact(string predicate, string expected)
    {
        var database = await CreateAsync();
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(database, $"SELECT id FROM t WHERE {predicate}", FilterPlan);
        await Assert.That(result).IsEqualTo(expected);
    }

    /// <summary>Orders tiny values distinctly in full sort and top-N scans.</summary>
    /// <param name="clause">Ordering and optional limit.</param>
    /// <param name="plan">Expected lowering.</param>
    /// <param name="expected">Ordered row identifiers.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("ORDER BY d ASC NULLS LAST, id ASC", "scan, sort, projection", "id=Int32:3;\nid=Int32:2;\nid=Int32:0;\nid=Int32:5;\nid=Int32:1;\nid=Int32:4;\n")]
    [Arguments("ORDER BY d DESC NULLS LAST, id ASC LIMIT 3", "scan, top n, projection", "id=Int32:1;\nid=Int32:0;\nid=Int32:5;\n")]
    public async Task TinyValues_Ordering_DistinguishesRepresentedValues(string clause, string plan, string expected)
    {
        var database = await CreateAsync();
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(database, $"SELECT id FROM t {clause}", plan);
        await Assert.That(result).IsEqualTo(expected);
    }

    /// <summary>Creates a finite collection of tiny, zero, repeated and null DOUBLE values.</summary>
    /// <returns>The populated database.</returns>
    private static async Task<Database> CreateAsync()
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE t (id INTEGER, d DOUBLE)", CancellationToken.None);
        _ = await database.ExecuteSqlAsync("INSERT INTO t VALUES (0, 1e-300), (1, 2e-300), (2, 0e0), (3, -1e-300), (4, NULL), (5, 1e-300)", CancellationToken.None);
        return database;
    }
}
