// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks narrow integer filters and distinct reductions on all execution paths.</summary>
public sealed class SqlVectorizedSmallFilterTests
{
    /// <summary>Compares boundaries, membership and ranges while excluding nulls.</summary>
    /// <param name="type">SQL column type.</param>
    /// <param name="minimum">Minimum representable value.</param>
    /// <param name="maximum">Maximum representable value.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("TINYINT", "-128", "127")]
    [Arguments("SMALLINT", "-32768", "32767")]
    [Arguments("UTINYINT", "0", "255")]
    [Arguments("USMALLINT", "0", "65535")]
    [Arguments("UINTEGER", "0", "4294967295")]
    public async Task ComparisonsMembershipAndRanges(string type, string minimum, string maximum)
    {
        var db = await CreateAsync(type, minimum, maximum);
        const int Pair = 2;
        const int Endpoints = 3;
        const int NonNull = 4;
        (string Predicate, long Expected)[] cases =
        [
            ($"a = {minimum}", 1),
            ($"a <> {maximum}", Pair),
            ($"a >= {maximum}", Pair),
            ($"a < {maximum}", Pair),
            ($"a IN ({minimum},{maximum},NULL)", Endpoints),
            ($"a NOT IN ({minimum},NULL)", 0),
            ($"a BETWEEN {minimum} AND {maximum}", NonNull),
            ($"a NOT BETWEEN {minimum} AND 1", Pair),
        ];
        foreach (var (predicate, expected) in cases)
        {
            var actual = await SqlVectorizedFixture.AssertEquivalentAsync(db, $"SELECT COUNT(*) AS n FROM t WHERE {predicate}", SqlVectorizedFixture.FilteredAggregate);
            await Assert.That(actual).IsEqualTo($"n=Int64:{expected};\n");
        }
    }

    /// <summary>Checks separate aggregate filters and distinct values including nulls and duplicate boundaries.</summary>
    /// <param name="type">SQL column type.</param>
    /// <param name="minimum">Minimum representable value.</param>
    /// <param name="maximum">Maximum representable value.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("TINYINT", "-128", "127")]
    [Arguments("SMALLINT", "-32768", "32767")]
    [Arguments("UTINYINT", "0", "255")]
    [Arguments("USMALLINT", "0", "65535")]
    [Arguments("UINTEGER", "0", "4294967295")]
    public async Task FilteredDistinct(string type, string minimum, string maximum)
    {
        var db = await CreateAsync(type, minimum, maximum);
        var actual = await SqlVectorizedFixture.AssertEquivalentAsync(
            db,
            $"SELECT COUNT(DISTINCT a) AS all_values, COUNT(DISTINCT a) FILTER (WHERE a IN ({minimum},{maximum})) AS edges, "
            + $"COUNT(*) FILTER (WHERE a BETWEEN {minimum} AND {maximum}) AS present, "
            + "COUNT(DISTINCT a) FILTER (WHERE a IS NULL) AS null_values FROM t",
            SqlVectorizedFixture.LocalAggregate);
        await Assert.That(actual).IsEqualTo("all_values=Int64:3;edges=Int64:2;present=Int64:4;null_values=Int64:0;\n");
    }

    /// <summary>Exercises null masks and local distinct sets across scan batch boundaries.</summary>
    /// <param name="type">SQL column type.</param>
    /// <param name="minimum">Minimum representable value.</param>
    /// <param name="maximum">Maximum representable value.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("TINYINT", "-128", "127")]
    [Arguments("SMALLINT", "-32768", "32767")]
    [Arguments("UTINYINT", "0", "255")]
    [Arguments("USMALLINT", "0", "65535")]
    [Arguments("UINTEGER", "0", "4294967295")]
    public async Task MultipleBatches(string type, string minimum, string maximum)
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync($"CREATE TABLE t (id INTEGER, a {type})", CancellationToken.None);
        _ = await db.ExecuteSqlAsync(
            $"INSERT INTO t SELECT i, CASE WHEN i % 4 = 0 THEN NULL WHEN i % 4 = 1 THEN {minimum} WHEN i % 4 = 2 THEN 1 ELSE {maximum} END FROM range(5000) r(i)",
            CancellationToken.None);
        var actual = await SqlVectorizedFixture.AssertEquivalentAsync(
            db,
            $"SELECT COUNT(*) AS rows, COUNT(DISTINCT a) FILTER (WHERE a IN ({minimum},{maximum})) AS edges, "
            + $"COUNT(*) FILTER (WHERE a BETWEEN {minimum} AND {maximum}) AS present FROM t WHERE id >= 2048",
            SqlVectorizedFixture.FilteredLocalAggregate);
        await Assert.That(actual).IsEqualTo("rows=Int64:2952;edges=Int64:2;present=Int64:2214;\n");
    }

    /// <summary>Creates a table with null, endpoint, interior and duplicate values.</summary>
    /// <param name="type">SQL column type.</param>
    /// <param name="minimum">Minimum representable value.</param>
    /// <param name="maximum">Maximum representable value.</param>
    /// <returns>Populated database.</returns>
    private static async Task<Database> CreateAsync(string type, string minimum, string maximum)
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync($"CREATE TABLE t (a {type})", CancellationToken.None);
        _ = await db.ExecuteSqlAsync($"INSERT INTO t VALUES (NULL), ({minimum}), (1), ({maximum}), ({maximum})", CancellationToken.None);
        return db;
    }
}
