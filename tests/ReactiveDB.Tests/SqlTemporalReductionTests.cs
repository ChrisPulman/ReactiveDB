// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks typed temporal reductions against both independent execution paths.</summary>
public sealed class SqlTemporalReductionTests
{
    /// <summary>Checks nullable temporal inputs, keys, distinct sets and temporal WHERE masks across batches.</summary>
    /// <param name="type">Temporal SQL type.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("DATE")]
    [Arguments("TIMESTAMP")]
    public async Task TemporalReductionsAndKeys(string type)
    {
        var db = await CreateAsync(type);
        const string terms = "COUNT(*) AS rows, COUNT(v) AS c, MIN(v) AS lo, MAX(v) AS hi, COUNT(DISTINCT v) AS distinct_values";
        var predicate = $"v >= {type} '1970-01-01' AND v < {type} '2024-03-01'";
        (string Sql, string Plan)[] queries =
        [
            ($"SELECT {terms} FROM temporal_values", SqlVectorizedFixture.Aggregate),
            ($"SELECT {terms} FROM temporal_values WHERE {predicate}", SqlVectorizedFixture.FilteredAggregate),
            ($"SELECT k, {terms} FROM temporal_values GROUP BY k", SqlVectorizedFixture.Grouped),
            ("SELECT v, COUNT(*) AS rows, COUNT(v) AS c FROM temporal_values GROUP BY v", SqlVectorizedFixture.Grouped),
            ($"SELECT k, g, {terms} FROM temporal_values GROUP BY k, g", SqlVectorizedFixture.Grouped),
            ($"SELECT g, k, {terms} FROM temporal_values GROUP BY g, k", SqlVectorizedFixture.Grouped),
            ("SELECT k, v, COUNT(*) AS rows, COUNT(v) AS c FROM temporal_values GROUP BY k, v", SqlVectorizedFixture.Grouped),
            ($"SELECT k, {terms} FROM temporal_values WHERE {predicate} GROUP BY k", SqlVectorizedFixture.FilteredGrouped),
            ($"SELECT k, g, {terms} FROM temporal_values WHERE {predicate} GROUP BY k, g", SqlVectorizedFixture.FilteredGrouped),
        ];
        foreach (var (sql, plan) in queries)
        {
            var result = await SqlVectorizedFixture.AssertEquivalentAsync(db, sql, plan);
            await Assert.That(result.StartsWith('!')).IsFalse();
        }
    }

    /// <summary>Checks independent local masks and distinct sets while preserving all-null and unselected groups.</summary>
    /// <param name="type">Temporal SQL type.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("DATE")]
    [Arguments("TIMESTAMP")]
    public async Task LocalFiltersKeepTemporalStateIndependent(string type)
    {
        var db = await CreateAsync(type);
        var terms = "COUNT(v) AS c, MIN(v) FILTER (WHERE id < 2500) AS lo, "
            + "MAX(v) FILTER (WHERE id >= 2500) AS hi, "
            + "COUNT(DISTINCT v) FILTER (WHERE id < 2500) AS first_values, "
            + "COUNT(DISTINCT v) FILTER (WHERE id >= 2500) AS last_values, "
            + $"COUNT(v) FILTER (WHERE v >= {type} '1970-01-01') AS modern_values";
        (string Sql, string Plan)[] queries =
        [
            ($"SELECT {terms} FROM temporal_values", SqlVectorizedFixture.LocalAggregate),
            ($"SELECT {terms} FROM temporal_values WHERE id > 100", SqlVectorizedFixture.FilteredLocalAggregate),
            ($"SELECT k, {terms} FROM temporal_values GROUP BY k", SqlVectorizedFixture.LocalGrouped),
            ($"SELECT k, g, {terms} FROM temporal_values WHERE id > 100 GROUP BY k, g", SqlVectorizedFixture.FilteredLocalGrouped),
        ];
        foreach (var (sql, plan) in queries)
        {
            var result = await SqlVectorizedFixture.AssertEquivalentAsync(db, sql, plan);
            await Assert.That(result.StartsWith('!')).IsFalse();
        }

        var empty = await SqlVectorizedFixture.AssertEquivalentAsync(
            db,
            "SELECT COUNT(v) FILTER (WHERE id < 0) AS c, MIN(v) FILTER (WHERE id < 0) AS lo, "
            + "MAX(v) FILTER (WHERE id < 0) AS hi, COUNT(DISTINCT v) FILTER (WHERE id < 0) AS d FROM temporal_values",
            SqlVectorizedFixture.LocalAggregate);
        await Assert.That(empty.Trim()).IsEqualTo("c=Int64:0;lo=:;hi=:;d=Int64:0;");
    }

    /// <summary>Checks empty and all-null global reductions return SQL null extrema and zero counts.</summary>
    /// <param name="type">Temporal SQL type.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("DATE")]
    [Arguments("TIMESTAMP")]
    public async Task EmptyAndNullInputs(string type)
    {
        var db = await CreateAsync(type);
        const string terms = "COUNT(v) AS c, MIN(v) AS lo, MAX(v) AS hi, COUNT(DISTINCT v) AS d";
        foreach (var predicate in new[] { "id < 0", "v IS NULL" })
        {
            var result = await SqlVectorizedFixture.AssertEquivalentAsync(
                db,
                $"SELECT {terms} FROM temporal_values WHERE {predicate}",
                SqlVectorizedFixture.FilteredAggregate);
            await Assert.That(result.Trim()).IsEqualTo("c=Int64:0;lo=:;hi=:;d=Int64:0;");
        }

        _ = await SqlVectorizedFixture.AssertEquivalentAsync(
            db,
            $"SELECT k, g, {terms} FROM temporal_values WHERE v IS NULL GROUP BY k, g",
            SqlVectorizedFixture.FilteredGrouped);
    }

    /// <summary>Creates repeated dates and fractional timestamps, nullable temporal keys and an all-null value group.</summary>
    /// <param name="type">Temporal SQL type.</param>
    /// <returns>Populated database.</returns>
    private static async Task<Database> CreateAsync(string type)
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync($"CREATE TABLE temporal_values (id BIGINT, k {type}, g INTEGER, v {type})", CancellationToken.None);
        var last = type == "DATE" ? "2024-02-29" : "2024-02-29 23:59:59.123456";
        _ = await db.ExecuteSqlAsync(
            $"INSERT INTO temporal_values SELECT i, CASE WHEN i % 7 = 0 THEN NULL WHEN i % 3 = 0 THEN {type} '1969-12-31' ELSE {type} '2024-02-29' END, "
            + "CASE WHEN i % 11 = 0 THEN NULL ELSE i % 3 END, "
            + $"CASE WHEN i % 3 = 2 OR i % 13 = 0 THEN NULL WHEN i % 5 = 0 THEN {type} '0001-01-01' "
            + $"WHEN i % 5 = 1 THEN {type} '1969-12-31' WHEN i % 5 = 2 THEN {type} '1970-01-01' "
            + $"WHEN i % 5 = 3 THEN {type} '{last}' ELSE {type} '9999-12-31' END FROM range(5000) r(i)",
            CancellationToken.None);
        return db;
    }
}
