// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks that LAG and LEAD declare one type for the value and a different default.</summary>
public sealed class NavigationDefaultTypeTests
{
    /// <summary>Widening, literal adoption and the variant fallback do not depend on the rows.</summary>
    /// <param name="arguments">Value, distance and default.</param>
    /// <param name="type">Declared result type.</param>
    /// <param name="expected">Stored values as JSON.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("b, 1, 0", "BIGINT", "0|10")]
    [Arguments("i, 1, b", "BIGINT", "10|1")]
    [Arguments("i, 1, 0.5", "DECIMAL(28,1)", "0.5|1.0")]
    [Arguments("d, 1, 0", "DECIMAL(12,2)", "0.00|1.25")]
    [Arguments("f, 1, 0", "DOUBLE", "0|1.5")]
    [Arguments("bo, 1, 0", "INTEGER", "0|1")]
    [Arguments("bo, 1, d", "DECIMAL(9,2)", "1.25|1.00")]
    [Arguments("i, 1, '99999999999999'", "VARIANT", "\"99999999999999\"|1")]
    [Arguments("i, 1, NULL", "INTEGER", "null|1")]
    [Arguments("NULL, 1, b", "BIGINT", "10|null")]
    [Arguments("NULL, 1, NULL", "INTEGER", "null|null")]
    [Arguments("i, 1, '7'", "INTEGER", "7|1")]
    [Arguments("s, 1, 'none'", "VARCHAR", "\"none\"|\"x\"")]
    [Arguments("i, 1, 'none'", "VARIANT", "\"none\"|1")]
    [Arguments("NULL, 1, 'none'", "VARCHAR", "\"none\"|null")]
    [Arguments("i, 1, s", "VARIANT", "\"x\"|1")]
    [Arguments("l, 1, 0", "VARIANT", "0|[1,2]")]
    [Arguments("i, 1, l", "VARIANT", "[1,2]|1")]
    [Arguments("st, 1, l", "VARIANT", "[1,2]|{\"a\":1,\"b\":\"q\"}")]
    [Arguments("l, 1, ls", "VARIANT", "[\"a\",\"b\"]|[1,2]")]
    [Arguments("ls, 1, []", "VARCHAR[]", "[]|[\"a\",\"b\"]")]
    [Arguments("lb, 1, [0]", "BIGINT[]", "[0]|[1,2]")]
    [Arguments("l3, 1, l", "INTEGER[]", "[1,2]|[1,2,3]")]
    [Arguments("st, 1, {'a': 0, 'b': 'z'}", "STRUCT(a BIGINT, b VARCHAR)", "{\"a\":0,\"b\":\"z\"}|{\"a\":1,\"b\":\"q\"}")]
    [Arguments("st, 1, {'a': 'z', 'b': 'z'}", "VARIANT", "{\"a\":\"z\",\"b\":\"z\"}|{\"a\":1,\"b\":\"q\"}")]
    [Arguments("m, 1, MAP {'z': 0}", "MAP(VARCHAR, BIGINT)", "{\"z\":0}|{\"k\":1}")]
    [Arguments("i * 2, 1, 0", "INTEGER", "0|2")]
    [Arguments("i, 1, b - 1", "BIGINT", "9|1")]
    [Arguments("b, 1, -i", "BIGINT", "-1|10")]
    [Arguments("i, 1, i / 2", "DOUBLE", "0.5|1")]
    [Arguments("list_aggregate(l, op), 1, 0", "VARIANT", "0|3")]
    [Arguments("list_aggregate(l, op), 1, 'x'", "VARIANT", "\"x\"|3")]
    public async Task MixedDefaultsKeepOneType(string arguments, string type, string expected)
    {
        var database = await BoundTypeAssertions.CheckAsync($"lag({arguments}) OVER (ORDER BY id)", type);
        await Assert.That(await BoundTypeAssertions.TextAsync(database, "to_json(v)", BoundTypeAssertions.Populated)).IsEqualTo(expected);
    }

    /// <summary>Temporal and wide numeric values widen, adopt a valid literal or keep their own type. JSON cannot show them, so text does.</summary>
    /// <param name="arguments">Value, distance and default.</param>
    /// <param name="type">Declared result type.</param>
    /// <param name="expected">Stored values as text.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("dt, 1, ts", "TIMESTAMP", "2024-01-01 01:02:03|2024-01-01 00:00:00")]
    [Arguments("dt, 1, '2000-01-01'", "DATE", "2000-01-01|2024-01-01")]
    [Arguments("dt, 1, 'none'", "VARIANT", "none|2024-01-01")]
    [Arguments("dt, 1, tm", "VARIANT", "01:02:03|2024-01-01")]
    [Arguments("h, 1, 0.5", "VARIANT", "0.5|100")]
    [Arguments("g, 1, d", "VARIANT", "1.25|1000")]
    [Arguments("d, 1, g", "VARIANT", "1000|1.25")]
    [Arguments("i, 1, h * 2", "VARIANT", "200|1")]
    public async Task TextCheckedDefaultsKeepOneType(string arguments, string type, string expected)
    {
        var database = await BoundTypeAssertions.CheckAsync($"lag({arguments}) OVER (ORDER BY id)", type);
        await Assert.That(await BoundTypeAssertions.TextAsync(database, "CAST(v AS VARCHAR)", BoundTypeAssertions.Populated)).IsEqualTo(expected);
    }

    /// <summary>Tagged values widen their shared members.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task UnionDefaultWidensMembers()
    {
        var database = await BoundTypeAssertions.CheckAsync("lag(un, 1, CAST(union_value(n := 7) AS UNION(n BIGINT, t VARCHAR))) OVER (ORDER BY id)", "UNION(n BIGINT, t VARCHAR)");
        await Assert.That(await BoundTypeAssertions.TextAsync(database, "union_extract(v, 'n')", BoundTypeAssertions.Populated)).IsEqualTo("7|1");
    }

    /// <summary>The null-skipping and argument-ordered forms use the same rule as the plain form.</summary>
    /// <param name="call">Navigation call.</param>
    /// <param name="type">Declared result type.</param>
    /// <param name="expected">Stored values.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("lead(i, 1, 0.5 IGNORE NULLS)", "DECIMAL(28,1)", "2.0|0.5")]
    [Arguments("lead(i, 1, 'none' IGNORE NULLS)", "VARIANT", "2|none")]
    [Arguments("lead(i, 1, 0.5 ORDER BY id)", "DECIMAL(28,1)", "2.0|0.5")]
    [Arguments("lead(i, 1, 'none' ORDER BY id IGNORE NULLS)", "VARIANT", "2|none")]
    public async Task ModifiersUseTheSameType(string call, string type, string expected)
    {
        var database = await BoundTypeAssertions.CheckAsync($"{call} OVER (ORDER BY id ROWS BETWEEN UNBOUNDED PRECEDING AND UNBOUNDED FOLLOWING)", type);
        await Assert.That(await BoundTypeAssertions.TextAsync(database, "CAST(v AS VARCHAR)", BoundTypeAssertions.Populated)).IsEqualTo(expected);
    }

    /// <summary>A promoted call does not change another call over the same expression.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task PromotionKeepsSiblingCallsUnchanged()
    {
        const decimal promoted = 1.0M;
        var database = await BoundTypeAssertions.SourceAsync();
        const string sql = "SELECT lag(i, 1, 0.5 IGNORE NULLS) OVER w AS wide, first_value(i IGNORE NULLS) OVER w AS narrow FROM t WINDOW w AS (ORDER BY id)";
        var rows = await database.Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows[1]["wide"]).IsEqualTo(promoted);
        await Assert.That(rows[1]["narrow"]).IsEqualTo(1);
    }

    /// <summary>A direct query keeps the original value types under a variant declaration.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task VariantDefaultKeepsDirectValues()
    {
        var database = await BoundTypeAssertions.SourceAsync();
        var rows = await database.Current.QuerySql("SELECT lag(i, 1, 'none') OVER (ORDER BY id) AS v FROM t", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows[0]["v"]).IsEqualTo("none");
        await Assert.That(rows[1]["v"]).IsEqualTo(1);
    }

    /// <summary>The declared type now applies to enclosing expressions, so an unrelated alternative needs a cast.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EnclosingExpressionUsesTheDeclaredType()
    {
        var database = await BoundTypeAssertions.SourceAsync();
        const string call = "lag(i, 1, 0.5) OVER (ORDER BY id)";
        await Assert.That(async () => await database.Current.QuerySql($"SELECT coalesce({call}, s) AS v FROM t", CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
        await Assert.That(await BoundTypeAssertions.TextAsync(database, $"coalesce(CAST({call} AS VARCHAR), s)", "t")).IsEqualTo("0.5|1.0");
    }
}
