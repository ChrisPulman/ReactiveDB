// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks literal prefix and suffix predicates across SQL execution paths.</summary>
public sealed class VectorTextAffixLiteralTests
{
    /// <summary>Expected filtered projection plan.</summary>
    private const string FilterProjection = "scan, filter, projection";

    /// <summary>Applies ordinal matching to quoted, empty and Unicode literal arguments.</summary>
    /// <param name="predicate">SQL predicate.</param>
    /// <param name="expected">Expected identities in scan order.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("starts_with(s, 'can''t')", "id=Int32:2;\n")]
    [Arguments("prefix(s, 'CAN''T')", "id=Int32:3;\n")]
    [Arguments("starts_with(s, 'pré😀')", "id=Int32:4;\n")]
    [Arguments("prefix(s, 'é')", "id=Int32:5;\n")]
    [Arguments("starts_with(s, 'é')", "id=Int32:6;\n")]
    [Arguments("prefix(s, '😀')", "id=Int32:9;\n")]
    [Arguments("ends_with(s, 'α😀')", "id=Int32:2;\nid=Int32:3;\n")]
    [Arguments("suffix(s, 'fin')", "id=Int32:4;\nid=Int32:5;\nid=Int32:6;\n")]
    [Arguments("ends_with(s, '''quote')", "id=Int32:8;\n")]
    [Arguments("suffix(s, ', (x)')", "id=Int32:7;\n")]
    [Arguments("starts_with(s, '')", "id=Int32:1;\nid=Int32:2;\nid=Int32:3;\nid=Int32:4;\nid=Int32:5;\nid=Int32:6;\nid=Int32:7;\nid=Int32:8;\nid=Int32:9;\n")]
    [Arguments("suffix(s, '')", "id=Int32:1;\nid=Int32:2;\nid=Int32:3;\nid=Int32:4;\nid=Int32:5;\nid=Int32:6;\nid=Int32:7;\nid=Int32:8;\nid=Int32:9;\n")]
    [Arguments("NOT starts_with(s, 'can''t') AND id >= 7", "id=Int32:7;\nid=Int32:8;\nid=Int32:9;\n")]
    public async Task LiteralAffixesMatchRowEngine(string predicate, string expected)
    {
        var db = await CreateAsync();
        var actual = await SqlVectorizedFixture.AssertEquivalentAsync(db, $"SELECT id FROM t WHERE {predicate}", FilterProjection);
        await Assert.That(actual).IsEqualTo(expected);
    }

    /// <summary>Uses independent literal affix predicates for local aggregate filters.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task AggregateFilters()
    {
        var db = await CreateAsync();
        const string sql = "SELECT COUNT(*) FILTER (WHERE starts_with(s, 'can''t')) AS a, COUNT(*) FILTER (WHERE suffix(s, 'fin')) AS b FROM t";
        var actual = await SqlVectorizedFixture.AssertEquivalentAsync(db, sql, SqlVectorizedFixture.LocalAggregate);
        await Assert.That(actual).IsEqualTo("a=Int64:1;b=Int64:3;\n");
    }

    /// <summary>Preserves Unicode and null selection across more than one batch.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task LiteralAffixesAcrossBatches()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (s VARCHAR)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync(
            "INSERT INTO t SELECT CASE WHEN i % 5 = 0 THEN NULL WHEN i % 5 = 1 THEN 'é😀' WHEN i % 5 = 2 THEN 'é😁' ELSE 'x' END FROM range(4100) r(i)",
            CancellationToken.None);
        const string sql = "SELECT COUNT(*) AS c FROM t WHERE starts_with(s, 'é') AND ends_with(s, '😀')";
        var actual = await SqlVectorizedFixture.AssertEquivalentAsync(db, sql, SqlVectorizedFixture.FilteredAggregate);
        await Assert.That(actual).IsEqualTo("c=Int64:820;\n");
        await Assert.That(await SqlVectorizedFixture.PlanAsync(db, $"EXPLAIN ANALYZE {sql}", "vectorized_batches")).IsEqualTo("3");
    }

    /// <summary>Creates null, empty, escaped and Unicode string examples.</summary>
    /// <returns>A populated database.</returns>
    private static async Task<Database> CreateAsync()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (id INTEGER, s VARCHAR)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync(
            "INSERT INTO t VALUES (0,NULL),(1,''),(2,'can''t α😀'),(3,'CAN''T α😀'),(4,'pré😀 fin'),"
            + "(5,'é fin'),(6,'é fin'),(7,'alpha, (x)'),(8,'x''quote'),(9,'😀')", CancellationToken.None);
        return db;
    }
}
