// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks ordinal text batch selection against SQL row execution.</summary>
public sealed class SqlVectorizedTextTests
{
    /// <summary>Selection validates candidate order, output capacity and null operands.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SelectionBounds()
    {
        string?[] values = ["x", null];
        var output = new int[values.Length];
        var duplicates = new int[values.Length];
        var token = CancellationToken.None;
        await Assert.That(() => SqlOrdinalTextSelection.Filter(values, "x", (VectorComparison)(-1), null, output, token)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(SqlOrdinalTextSelection.Filter(values, null, VectorComparison.NotEqual, null, output, token)).IsEqualTo(0);
        await Assert.That(() => SqlOrdinalTextSelection.Filter(values, "x", VectorComparison.Equal, null, [], token)).Throws<ArgumentException>();
        await Assert.That(() => SqlOrdinalTextSelection.Filter(values, "x", VectorComparison.Equal, new[] { values.Length }, output, token)).Throws<ArgumentException>();
        await Assert.That(() => SqlOrdinalTextSelection.Filter(values, "x", VectorComparison.Equal, duplicates, output, token)).Throws<ArgumentException>();
    }

    /// <summary>Text comparisons preserve null semantics, quoting and ordinal case distinctions.</summary>
    /// <param name="predicate">Text selection predicate.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("s = 'x'")]
    [Arguments("s <> 'x'")]
    [Arguments("s != 'x'")]
    [Arguments("'x' = s")]
    [Arguments("'x' <> s")]
    [Arguments("s = ''")]
    [Arguments("s = 'can''t'")]
    [Arguments("s = 'é'")]
    [Arguments("s = 'X'")]
    public async Task EqualityAndInequalityMatchRowEngine(string predicate)
    {
        var db = await CreateAsync();
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(
            db,
            $"SELECT COUNT(*) AS c, SUM(a) AS s FROM t WHERE {predicate}",
            SqlVectorizedFixture.FilteredAggregate);
        await Assert.That(result.StartsWith('!')).IsFalse();
    }

    /// <summary>Text selections combine with integral and null predicates across multiple batches.</summary>
    /// <param name="predicate">Compound selection predicate.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("s = 'x' AND a > 5")]
    [Arguments("s <> 'x' OR a < 0")]
    [Arguments("(s = 'x' OR s = 'X') AND a BETWEEN 2 AND 8")]
    [Arguments("s = 'x' OR s IS NULL")]
    [Arguments("s IS NOT NULL AND s != 'x'")]
    public async Task MixedPredicatesMatchRowEngine(string predicate)
    {
        var db = await CreateAsync();
        _ = await db.ExecuteSqlAsync("INSERT INTO t SELECT CASE WHEN i % 3 = 0 THEN NULL WHEN i % 3 = 1 THEN 'x' ELSE 'X' END, i % 11 FROM range(5000) r(i)", CancellationToken.None);
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(
            db,
            $"SELECT COUNT(*) AS c, SUM(a) AS s FROM t WHERE {predicate}",
            SqlVectorizedFixture.FilteredAggregate);
        await Assert.That(result.StartsWith('!')).IsFalse();
    }

    /// <summary>SQL unknown text comparisons exclude null rows in either comparison direction.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NullRowsAreExcluded()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (s VARCHAR, a INTEGER)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("INSERT INTO t VALUES (NULL, 1), (NULL, 2)", CancellationToken.None);
        foreach (var predicate in new[] { "s = 'x'", "s != 'x'", "'x' <> s" })
        {
            var result = await SqlVectorizedFixture.AssertEquivalentAsync(
                db,
                $"SELECT COUNT(*) AS c FROM t WHERE {predicate}",
                SqlVectorizedFixture.FilteredAggregate);
            await Assert.That(result).StartsWith("c=Int64:0;");
        }
    }

    /// <summary>Explicit linguistic comparison policies retain their SQL collation behavior through fallback.</summary>
    /// <param name="predicate">Collated comparison.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("s COLLATE nocase = 'X'")]
    [Arguments("s COLLATE noaccent = 'e'")]
    [Arguments("s COLLATE nfc = 'é'")]
    public async Task CollationsFallBack(string predicate)
    {
        var db = await CreateAsync();
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(
            db,
            $"SELECT COUNT(*) AS c FROM t WHERE {predicate}",
            SqlVectorizedFixture.None);
        await Assert.That(result.StartsWith('!')).IsFalse();
    }

    /// <summary>Creates text values covering null, empty, escaped, case and normalization distinctions.</summary>
    /// <returns>Database containing the fixture.</returns>
    private static async Task<Database> CreateAsync()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (s VARCHAR, a INTEGER)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("INSERT INTO t VALUES (NULL, 1), ('x', 2), ('X', 3), ('', 4), ('can''t', 5), ('é', 6), ('é', 7), ('e', 8), ('x', NULL)", CancellationToken.None);
        return db;
    }
}
