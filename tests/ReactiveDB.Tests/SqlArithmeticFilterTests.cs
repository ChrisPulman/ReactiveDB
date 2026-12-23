// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB.Tests;

/// <summary>Checks arithmetic predicates in aggregate-local filters.</summary>
public sealed class SqlArithmeticFilterTests
{
    /// <summary>Shared arithmetic mask.</summary>
    private const string Shared = "a + 1 > 0";

    /// <summary>Independent mask using another nullable column.</summary>
    private const string Other = "b * 2 <= 4";

    /// <summary>Outer arithmetic selection.</summary>
    private const string Outer = " WHERE a - 1 >= 0";

    /// <summary>Global reductions on direct inputs using shared and independent masks.</summary>
    private const string Query = $"SELECT COUNT(*) FILTER (WHERE {Shared}) AS shared_rows, "
        + $"COUNT(a) FILTER (WHERE {Shared}) AS shared_count, SUM(a) FILTER (WHERE {Shared}) AS total, "
        + $"AVG(a) FILTER (WHERE {Shared}) AS average, MIN(a) FILTER (WHERE {Shared}) AS low, "
        + $"MAX(a) FILTER (WHERE {Shared}) AS high, COUNT(DISTINCT a) FILTER (WHERE {Shared}) AS distinct_count, "
        + $"COUNT(*) FILTER (WHERE {Other}) AS other_rows, SUM(b) FILTER (WHERE {Other}) AS other_total, "
        + "COUNT(*) FILTER (WHERE a + 1 > 100) AS absent_count, MIN(b) FILTER (WHERE a + 1 > 100) AS absent_min, "
        + "COUNT(*) AS all_rows, SUM(a) AS all_total FROM t";

    /// <summary>Two full batches and a partial tail.</summary>
    private const int MultiBatchRows = (SqlVectorizedScan.Capacity * 2) + 3;

    /// <summary>Shared, independent and empty masks produce the expected concrete reductions.</summary>
    /// <param name="outer">Whether an arithmetic WHERE clause also selects rows.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task SharedAndIndependentMasks(bool outer)
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (a INTEGER, b INTEGER)", token);
        _ = await db.ExecuteSqlAsync("INSERT INTO t VALUES (-2,1), (0,2), (1,3), (1,NULL), (3,-1), (NULL,0)", token);
        var sql = outer ? $"{Query}{Outer}" : Query;
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(
            db,
            sql,
            outer ? SqlVectorizedFixture.FilteredLocalAggregate : SqlVectorizedFixture.LocalAggregate);
        await Assert.That(result.StartsWith('!')).IsFalse();
        var row = await db.Current.QuerySql(sql, token).SingleAsync();
        const long three = 3;
        const long four = 4;
        const long two = 2;
        const long five = 5;
        const decimal filteredAverage = 5M / 3M;
        const decimal allAverage = 1.25M;
        await Assert.That(row["shared_rows"]).IsEqualTo(outer ? three : four);
        await Assert.That(row["shared_count"]).IsEqualTo(outer ? three : four);
        await Assert.That(Convert.ToInt64(row["total"], CultureInfo.InvariantCulture)).IsEqualTo(five);
        await Assert.That(Convert.ToDecimal(row["average"], CultureInfo.InvariantCulture)).IsEqualTo(outer ? filteredAverage : allAverage);
        await Assert.That(row["low"]).IsEqualTo(outer ? 1 : 0);
        await Assert.That(row["high"]).IsEqualTo((int)three);
        await Assert.That(row["distinct_count"]).IsEqualTo(outer ? two : three);
        await AssertOtherMasksAsync(row, outer);
    }

    /// <summary>Masks and outer arithmetic filtering remain equivalent across batch boundaries.</summary>
    /// <param name="rows">Number of generated rows.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(SqlVectorizedScan.Capacity)]
    [Arguments(MultiBatchRows)]
    public async Task FiltersCrossBatchBoundaries(int rows)
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (a INTEGER, b INTEGER)", token);
        var count = rows.ToString(CultureInfo.InvariantCulture);
        _ = await db.ExecuteSqlAsync(
            $"INSERT INTO t SELECT CASE WHEN i % 11 = 0 THEN NULL ELSE i % 7 - 3 END, CASE WHEN i % 13 = 0 THEN NULL ELSE i % 5 - 2 END FROM range({count}) r(i)",
            token);
        var local = await SqlVectorizedFixture.AssertEquivalentAsync(db, Query, SqlVectorizedFixture.LocalAggregate);
        var filtered = await SqlVectorizedFixture.AssertEquivalentAsync(db, $"{Query}{Outer}", SqlVectorizedFixture.FilteredLocalAggregate);
        await Assert.That(local.StartsWith('!')).IsFalse();
        await Assert.That(filtered.StartsWith('!')).IsFalse();
    }

    /// <summary>Checks the independent, empty and unfiltered aggregate results.</summary>
    /// <param name="row">Aggregate result.</param>
    /// <param name="outer">Whether the outer filter was applied.</param>
    /// <returns>Test completion.</returns>
    private static async Task AssertOtherMasksAsync(IReadOnlyDictionary<string, object?> row, bool outer)
    {
        const long two = 2;
        const long three = 3;
        const long four = 4;
        const long five = 5;
        const long six = 6;
        await Assert.That(row["other_rows"]).IsEqualTo(outer ? 1L : four);
        await Assert.That(Convert.ToInt64(row["other_total"], CultureInfo.InvariantCulture)).IsEqualTo(outer ? -1L : two);
        await Assert.That(row["absent_count"]).IsEqualTo(0L);
        await Assert.That(row["absent_min"]).IsNull();
        await Assert.That(row["all_rows"]).IsEqualTo(outer ? three : six);
        await Assert.That(Convert.ToInt64(row["all_total"], CultureInfo.InvariantCulture)).IsEqualTo(outer ? five : three);
    }
}
