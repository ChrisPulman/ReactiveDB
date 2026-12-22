// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks collation metadata carried by joined derived relations and views.</summary>
public sealed class SqlJoinRelationCollationTests
{
    /// <summary>Applies collation to shared keys before evaluating a lateral join.</summary>
    /// <param name="predicate">Correlated inner filter.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("l.k IS NOT NULL")]
    [Arguments("l.k = 'e'")]
    public async Task LateralUsingCollation(string predicate)
    {
        var sql = $"""
            SELECT l.k, r.k FROM (SELECT 'É' COLLATE nocase.noaccent AS k) l
            JOIN LATERAL (SELECT 'e' AS k WHERE {predicate}) r USING (k)
            """;
        await GroupingAssertions.CheckAsync(sql, [["É", "e"]]);
    }

    /// <summary>Retains independent comparison policies for dependent multi-column joins.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task LateralCompositePolicies()
    {
        const string sql = """
            SELECT l.k, r.k, CAST(r.n AS BIGINT) AS matched_number FROM (SELECT 'É' COLLATE nocase.noaccent AS k, 1 AS n) l
            JOIN LATERAL (SELECT k, n FROM (VALUES ('e', 1), ('E', 2), ('x', 1)) t(k, n) WHERE l.n > 0) r USING (n, k)
            """;
        await GroupingAssertions.CheckAsync(sql, [["É", "e", 1L]]);
    }

    /// <summary>Uses outer policies when a correlated equality would otherwise use a raw-key lookup.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task CorrelatedLookupCollation()
    {
        const string sql = "SELECT l.k, r.k FROM (SELECT 'É' COLLATE nocase.noaccent AS k) l "
            + "JOIN LATERAL (SELECT k FROM (VALUES ('e')) source(k) WHERE source.k = l.k) r ON TRUE";
        await GroupingAssertions.CheckAsync(sql, [["É", "e"]]);
    }

    /// <summary>Checks equality joins and residual predicates against derived columns.</summary>
    /// <param name="predicate">Join predicate selecting the execution path.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("l.k = r.k")]
    [Arguments("l.k = r.k AND l.n < r.n")]
    [Arguments("l.k = r.k OR l.n = r.n")]
    public async Task DerivedColumnCollation(string predicate)
    {
        var sql = $"SELECT l.k, r.k FROM (SELECT 'É' COLLATE nocase.noaccent AS k, 1 AS n) l JOIN (SELECT 'e' AS k, 2 AS n) r ON {predicate}";
        await GroupingAssertions.CheckAsync(sql, [["É", "e"]]);
    }

    /// <summary>Checks collation propagation from the right relation.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task RightDerivedColumnCollation()
    {
        const string sql = "SELECT l.k, r.k FROM (SELECT 'e' AS k) l JOIN (SELECT 'É' COLLATE nocase.noaccent AS k) r ON l.k = r.k";
        await GroupingAssertions.CheckAsync(sql, [["e", "É"]]);
    }

    /// <summary>Retains metadata through two joins and a renamed nested projection.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task ChainedDerivedJoins()
    {
        const string sql = "SELECT a.k, b.k, c.k FROM (SELECT renamed AS k FROM (SELECT 'É' COLLATE nocase.noaccent AS renamed) nested) a "
            + "JOIN (SELECT 'e' AS k) b ON a.k = b.k JOIN (SELECT 'E' AS k) c ON a.k = c.k";
        await GroupingAssertions.CheckAsync(sql, [["É", "e", "E"]]);
    }

    /// <summary>Uses view projection metadata in optimized and residual join paths.</summary>
    /// <param name="predicate">Join predicate selecting the execution path.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("l.k = r.k")]
    [Arguments("l.k = r.k AND l.n < r.n")]
    [Arguments("l.k = r.k OR l.n = r.n")]
    public async Task DynamicViewCollation(string predicate)
    {
        var database = new Database();
        await database.ExecuteSqlAsync("CREATE VIEW collated_join_keys AS SELECT 'É' COLLATE nocase.noaccent AS k, 1 AS n", CancellationToken.None);
        var sql = $"SELECT l.k AS original, r.k AS matched FROM collated_join_keys l JOIN (SELECT 'e' AS k, 2 AS n) r ON {predicate}";
        var row = await database.Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["original"]).IsEqualTo("É");
        await Assert.That(row["matched"]).IsEqualTo("e");
    }

    /// <summary>Preserves view metadata through a derived projection and chained joins.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task ChainedDynamicViewJoins()
    {
        var database = new Database();
        await database.ExecuteSqlAsync("CREATE VIEW collated_chain_keys AS SELECT 'É' COLLATE nocase.noaccent AS k", CancellationToken.None);
        const string sql = "SELECT a.k AS original, c.k AS matched FROM (SELECT k FROM collated_chain_keys) a JOIN (SELECT 'e' AS k) b ON a.k = b.k JOIN (SELECT 'E' AS k) c ON a.k = c.k";
        var row = await database.Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["original"]).IsEqualTo("É");
        await Assert.That(row["matched"]).IsEqualTo("E");
    }

    /// <summary>Applies derived policies to generated USING equality and its coalesced output.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task DerivedUsingCollation()
    {
        const string sql = "SELECT k, k = 'e' AS matches FROM (SELECT 'É' COLLATE nocase.noaccent AS k) l "
            + "JOIN (SELECT 'e' AS k) r USING (k)";
        await GroupingAssertions.CheckAsync(sql, [["É", true]]);
    }

    /// <summary>Preserves the merged policy when a USING result becomes a chained input.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task ChainedUsingCollation()
    {
        const string sql = "SELECT k, k = 'e' AS matches FROM (SELECT 'É' COLLATE nocase.noaccent AS k) a "
            + "JOIN (SELECT 'e' AS k) b USING (k) JOIN (SELECT 'E' AS k) c USING (k)";
        await GroupingAssertions.CheckAsync(sql, [["É", true]]);
    }

    /// <summary>Rejects incompatible explicit policies in direct and chained USING joins.</summary>
    /// <param name="sql">Join containing incompatible comparison policies.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("SELECT k FROM (SELECT 'a' COLLATE nocase AS k) a JOIN (SELECT 'a' COLLATE noaccent AS k) b USING (k)")]
    [Arguments("SELECT k FROM (SELECT 'a' COLLATE nocase AS k) a JOIN (SELECT 'A' AS k) b USING (k) "
        + "JOIN (SELECT 'a' COLLATE noaccent AS k) c USING (k)")]
    public async Task IncompatibleUsingPolicies(string sql) =>
        await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
}
