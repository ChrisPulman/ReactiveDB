// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises casts in queries, grouping, and scalar expressions.</summary>
public sealed class SqlQueryCastTests
{
    /// <summary>Result column name.</summary>
    private const string ResultColumn = "result";

    /// <summary>Second input identifier.</summary>
    private const int Second = 2;

    /// <summary>Third input identifier.</summary>
    private const int Third = 3;

    /// <summary>The expected sum of the valid numeric input values.</summary>
    private const decimal Total = 5M;

    /// <summary>Uses a safe cast in a filter and projects the converted values.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task TryCastFiltersInvalidText()
    {
        const string sql = "SELECT id, TRY_CAST(text AS INTEGER) AS result "
            + "FROM (VALUES (1, 'bad'), (2, '2'), (3, '3'), (4, NULL)) t(id, text) "
            + "WHERE TRY_CAST(text AS INTEGER) >= 2 ORDER BY id";
        var rows = await ReadRowsAsync(sql);
        await Assert.That(rows.Count).IsEqualTo(Second);
        await Assert.That(rows[0]["id"]).IsEqualTo(Second);
        await Assert.That(rows[0][ResultColumn]).IsEqualTo(Second);
        await Assert.That(rows[1]["id"]).IsEqualTo(Third);
        await Assert.That(rows[1][ResultColumn]).IsEqualTo(Third);
    }

    /// <summary>Aggregates safely converted text and skips invalid or null inputs.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task SumUsesSafeConversion()
    {
        const string sql = "SELECT SUM(TRY_CAST(text AS INTEGER)) AS result "
            + "FROM (VALUES ('2'), ('bad'), ('3'), (NULL)) t(text)";
        var rows = await ReadRowsAsync(sql);
        await Assert.That(rows.Count).IsEqualTo(1);
        await Assert.That(rows[0][ResultColumn]).IsEqualTo(Total);
    }

    /// <summary>Groups rows by a converted key and orders by its alias.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task GroupByConvertedValue()
    {
        const string sql = "SELECT CAST(text AS INTEGER) AS result, COUNT(*) AS n "
            + "FROM (VALUES ('2'), ('02'), ('3')) t(text) GROUP BY ALL ORDER BY result";
        var rows = await ReadRowsAsync(sql);
        await Assert.That(rows.Count).IsEqualTo(Second);
        await Assert.That(rows[0][ResultColumn]).IsEqualTo(Second);
        await Assert.That(rows[0]["n"]).IsEqualTo((long)Second);
        await Assert.That(rows[1][ResultColumn]).IsEqualTo(Third);
        await Assert.That(rows[1]["n"]).IsEqualTo(1L);
    }

    /// <summary>Combines safe casts and a lazy case expression.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task CaseUsesConvertedValues()
    {
        const string sql = "SELECT CASE WHEN TRY_CAST(text AS INTEGER) IS NULL THEN 'invalid' "
            + "ELSE CAST(CAST(text AS INTEGER) AS VARCHAR) END AS result "
            + "FROM (VALUES ('bad'), ('002')) t(text)";
        var rows = await ReadRowsAsync(sql);
        await Assert.That(rows.Count).IsEqualTo(Second);
        await Assert.That(rows[0][ResultColumn]).IsEqualTo("invalid");
        await Assert.That(rows[1][ResultColumn]).IsEqualTo("2");
    }

    /// <summary>Chains shorthand casts with arithmetic and Boolean expressions.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task ShorthandCastsCompose()
    {
        const string sql = "SELECT ('42'::INTEGER + 1)::VARCHAR AS result, "
            + "'true'::BOOLEAN AS flag, (1 = 2)::VARCHAR AS label";
        var rows = await ReadRowsAsync(sql);
        await Assert.That(rows[0][ResultColumn]).IsEqualTo("43");
        await Assert.That((bool)rows[0]["flag"]!).IsTrue();
        await Assert.That(rows[0]["label"]).IsEqualTo("false");
    }

    /// <summary>Propagates null through both conversion forms.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task NullValuesStayNull()
    {
        const string sql = "SELECT CAST(NULL AS VARCHAR) AS first_value, NULL::INTEGER AS second_value, "
            + "TRY_CAST(NULL AS BOOLEAN) AS third_value";
        var rows = await ReadRowsAsync(sql);
        await Assert.That(rows[0]["first_value"]).IsNull();
        await Assert.That(rows[0]["second_value"]).IsNull();
        await Assert.That(rows[0]["third_value"]).IsNull();
    }

    /// <summary>Reads all rows from a query.</summary>
    /// <param name="sql">SQL query text.</param>
    /// <returns>Materialized results.</returns>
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
