// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks declared conditional result types and lazy evaluation.</summary>
public sealed class ConditionalTypeTests
{
    /// <summary>Promotes selected integers using every result branch.</summary>
    /// <param name="expression">Conditional SQL expression.</param>
    /// <param name="target">Expected SQL type.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("CASE WHEN TRUE THEN 1 ELSE 2::BIGINT END", "BIGINT")]
    [Arguments("CASE 1 WHEN 1 THEN 1 ELSE 2::BIGINT END", "BIGINT")]
    [Arguments("COALESCE(1, 2::BIGINT)", "BIGINT")]
    [Arguments("IF(TRUE, 1, 2::BIGINT)", "BIGINT")]
    [Arguments("IFNULL(1, 2::BIGINT)", "BIGINT")]
    [Arguments("NULLIF(1::BIGINT, 2)", "BIGINT")]
    [Arguments("CASE WHEN TRUE THEN 1 ELSE 2::DOUBLE END", "DOUBLE")]
    [Arguments("CASE 1 WHEN 1 THEN 1 ELSE 2::DOUBLE END", "DOUBLE")]
    [Arguments("COALESCE(1, 2::DOUBLE)", "DOUBLE")]
    [Arguments("IF(TRUE, 1, 2::DOUBLE)", "DOUBLE")]
    [Arguments("IFNULL(1, 2::DOUBLE)", "DOUBLE")]
    [Arguments("NULLIF(1::DOUBLE, 2)", "DOUBLE")]
    public async Task NumericPromotion(string expression, string target)
    {
        var db = new Database();
        var row = await db.Current.QuerySql($"SELECT {expression} AS value", CancellationToken.None).SingleAsync();
        var expected = target == "BIGINT" ? (object)1L : 1D;
        await Assert.That(row["value"]).IsEqualTo(expected);
        var schema = await db.Current.QuerySql($"DESCRIBE SELECT value AS renamed FROM (SELECT {expression} AS value WHERE FALSE) t", CancellationToken.None).SingleAsync();
        await Assert.That(schema["column_type"]).IsEqualTo(target);
    }

    /// <summary>Does not evaluate unselected result expressions.</summary>
    /// <param name="expression">Expression containing an invalid cast.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("CASE WHEN TRUE THEN 1 ELSE CAST('invalid' AS BIGINT) END")]
    [Arguments("CASE 1 WHEN 1 THEN 1 ELSE CAST('invalid' AS BIGINT) END")]
    [Arguments("COALESCE(1, CAST('invalid' AS BIGINT))")]
    [Arguments("IF(TRUE, 1, CAST('invalid' AS BIGINT))")]
    [Arguments("IFNULL(1, CAST('invalid' AS BIGINT))")]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task UnselectedInvalidCast(string expression) =>
        GroupingAssertions.CheckAsync($"SELECT {expression}", [[1L]]);

    /// <summary>Retains typed null branches without requiring rows.</summary>
    /// <param name="expression">Null-valued conditional.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("CASE WHEN TRUE THEN NULL::INTEGER ELSE NULL::BIGINT END")]
    [Arguments("CASE 1 WHEN 1 THEN NULL::INTEGER ELSE NULL::BIGINT END")]
    [Arguments("COALESCE(NULL::INTEGER, NULL::BIGINT)")]
    [Arguments("IF(TRUE, NULL::INTEGER, NULL::BIGINT)")]
    [Arguments("IFNULL(NULL::INTEGER, NULL::BIGINT)")]
    [Arguments("NULLIF(NULL::BIGINT, NULL::INTEGER)")]
    public async Task TypedNulls(string expression)
    {
        await GroupingAssertions.CheckAsync($"SELECT {expression}", [[null]]);
        var schema = await new Database().Current.QuerySql($"DESCRIBE SELECT value FROM (SELECT {expression} AS value WHERE FALSE) t", CancellationToken.None).SingleAsync();
        await Assert.That(schema["column_type"]).IsEqualTo("BIGINT");
    }

    /// <summary>Converts only selected text literals and retains typed aliases.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task LiteralConversion()
    {
        const int converted = 42;
        const int fallback = 3;
        await GroupingAssertions.CheckAsync("SELECT IF(TRUE, '42', 1), IF(FALSE, 2, '3'), COALESCE(1, 'bad')", [[converted, fallback, 1]]);
        await GroupingAssertions.CheckAsync("SELECT IFNULL(NULL, 'fallback'), IF(TRUE, 1::INT, 2::INTEGER)", [["fallback", 1]]);
        await GroupingAssertions.CheckAsync("SELECT IF(TRUE, TRUE, 0), IF(FALSE, FALSE, 1)", [[1, 1]]);
    }

    /// <summary>Rejects incompatible typed alternatives and invalid arity.</summary>
    /// <param name="expression">Invalid conditional expression.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("IF(TRUE, CAST('1' AS VARCHAR), 2)")]
    [Arguments("IF(TRUE, 1, DATE '2026-02-01')")]
    [Arguments("COALESCE(TIME '01:02:03', DATE '2026-01-01')")]
    [Arguments("COALESCE()")]
    [Arguments("IFNULL(1)")]
    [Arguments("IFNULL(1,2,3)")]
    public async Task InvalidTypes(string expression) =>
        await Assert.That(async () => await new Database().Current.QuerySql($"SELECT {expression}", CancellationToken.None).ToArrayAsync()).Throws<FormatException>();

    /// <summary>Checks dynamic scalar branches during struct expansion.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task DynamicScalar()
    {
        const string sql = "SELECT unnest(IF(FALSE,struct_pack(a := 1),1+0))";
        await Assert.That(static async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
    }

    /// <summary>Promotes temporal results to timestamps.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public Task TemporalPromotion()
    {
        var midnight = DateTime.Parse("2026-01-02", System.Globalization.CultureInfo.InvariantCulture);
        const string sql = "SELECT CASE WHEN TRUE THEN DATE '2026-01-02' ELSE TIMESTAMP '2026-01-03 12:00:00' END, "
            + "COALESCE(DATE '2026-01-02', TIMESTAMP '2026-01-03 12:00:00')";
        return GroupingAssertions.CheckAsync(sql, [[midnight, midnight]]);
    }

    /// <summary>Preserves inferred and dynamic struct fields in conditional projections.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task Records()
    {
        await GroupingAssertions.CheckAsync("SELECT unnest(IF(TRUE, struct_pack(a := 1), struct_pack(a := 2::BIGINT, b := 3)))", [[1L, null]]);
        await GroupingAssertions.CheckAsync("SELECT unnest(IF(FALSE, struct_pack(a := 1+2), struct_pack(b := 1)))", [[null, 1]]);
        await GroupingAssertions.CheckAsync("SELECT unnest(IF(TRUE, struct_pack(a := 1+0), NULL))", [[1]]);
    }

    /// <summary>Converts list elements to the common conditional element type.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ListPromotion() =>
        GroupingAssertions.CheckAsync("SELECT (CASE WHEN TRUE THEN [1,2] ELSE [3::BIGINT] END)[1], COALESCE([1], [2::DOUBLE])[1], IF(TRUE, [1], [2::BIGINT])[1]", [[1L, 1D, 1L]]);
}
