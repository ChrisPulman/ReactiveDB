// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks conversions driven by reference declarations.</summary>
public sealed class CastToTypeTests
{
    /// <summary>Checks typed nulls, rounding, null sources, and retained result types.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public Task TypedReferences()
    {
        const int integer = 42;
        const short rounded = 2;
        const decimal fixedPoint = 12.35M;
        const int literal = 8;
        const int unevaluated = 7;
        return GroupingAssertions.CheckAsync(
            "SELECT cast_to_type('42', NULL::INTEGER), cast_to_type(1.6, NULL::SMALLINT), "
            + "cast_to_type(12.345, NULL::DECIMAL(8,2)), cast_to_type(NULL, NULL::BIGINT), "
            + "typeof(cast_to_type(NULL, NULL::BIGINT)), cast_to_type(42, ''), cast_to_type('8', 0), cast_to_type('7', CAST('bad' AS INTEGER))",
            [[integer, rounded, fixedPoint, null, "BIGINT", "42", literal, unevaluated]]);
    }

    /// <summary>Checks declared columns when every reference value is null.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task ColumnReference()
    {
        var database = new Database();
        await database.ExecuteSqlAsync("CREATE TABLE t(i SMALLINT)", CancellationToken.None);
        await database.ExecuteSqlAsync("INSERT INTO t VALUES (NULL)", CancellationToken.None);
        var row = await database.Current.QuerySql("SELECT cast_to_type('17', i) AS v FROM t", CancellationToken.None).SingleAsync();
        const short expected = 17;
        await Assert.That(row["v"]).IsEqualTo(expected);
    }

    /// <summary>Rejects invalid calls and failing conversions.</summary>
    /// <param name="sql">Invalid query.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("SELECT cast_to_type()")]
    [Arguments("SELECT cast_to_type(1)")]
    [Arguments("SELECT cast_to_type(1, 2, 3)")]
    [Arguments("SELECT cast_to_type(1, NULL)")]
    [Arguments("SELECT cast_to_type(1, 1+2)")]
    [Arguments("SELECT cast_to_type('bad', NULL::INTEGER)")]
    [Arguments("SELECT cast_to_type(128, NULL::TINYINT)")]
    public async Task Invalid(string sql) =>
        await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync()).Throws<FormatException>();
}
