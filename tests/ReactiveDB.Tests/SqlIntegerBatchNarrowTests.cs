// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;

namespace ReactiveDB.Tests;

/// <summary>Checks integer arithmetic on narrow columns across batch execution modes.</summary>
public sealed class SqlIntegerBatchNarrowTests
{
    /// <summary>The ordinary value in the repeated input pattern.</summary>
    private const int OrdinaryValue = 3;

    /// <summary>The literal multiplier in the projected expressions.</summary>
    private const int Multiplier = 2;

    /// <summary>Checks arithmetic values, promotion and nulls across a complete batch and its tail.</summary>
    /// <param name="type">Column storage type.</param>
    /// <param name="low">A low value representable by the column.</param>
    /// <param name="high">A high value representable by the column.</param>
    /// <param name="resultType">Expected CLR type after integer promotion.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("TINYINT", -128L, 127L, "Int32")]
    [Arguments("UTINYINT", 0L, 255L, "Int32")]
    [Arguments("SMALLINT", -32_768L, 32_767L, "Int32")]
    [Arguments("USMALLINT", 0L, 65_535L, "Int32")]
    [Arguments("INTEGER", -100L, 100L, "Int32")]
    [Arguments("UINTEGER", 0L, 4_294_967_295L, "Int64")]
    public async Task NarrowColumnArithmeticMatchesRowEngine(string type, long low, long high, string resultType)
    {
        const int rows = SqlVectorizedScan.Capacity + 3;
        var database = new Database();
        _ = await database.ExecuteSqlAsync($"CREATE TABLE t (v {type})", CancellationToken.None);
        _ = await database.ExecuteSqlAsync(
            $"INSERT INTO t SELECT CASE WHEN i % 4 = 0 THEN NULL WHEN i % 4 = 1 THEN {low.ToString(CultureInfo.InvariantCulture)} "
            + $"WHEN i % 4 = 2 THEN {high.ToString(CultureInfo.InvariantCulture)} ELSE 3 END FROM range({rows.ToString(CultureInfo.InvariantCulture)}) r(i)",
            CancellationToken.None);

        const string sql = "SELECT v + 1 AS a, 1 + v AS b, v - 1 AS c, 1 - v AS d, v * 2 AS e, 2 * v AS f FROM t";
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(database, sql, "scan, computed projection");
        var expected = new StringBuilder("a=:;b=:;c=:;d=:;e=:;f=:;\n");
        AppendExpected(expected, low, resultType);
        AppendExpected(expected, high, resultType);
        AppendExpected(expected, OrdinaryValue, resultType);

        await Assert.That(result.StartsWith(expected.ToString(), StringComparison.Ordinal)).IsTrue();
        await Assert.That(result.AsSpan().Count('\n')).IsEqualTo(rows);
    }

    /// <summary>Appends an independently calculated non-null result row.</summary>
    /// <param name="text">Destination for the rendered row.</param>
    /// <param name="value">Input value.</param>
    /// <param name="resultType">Expected CLR result type.</param>
    private static void AppendExpected(StringBuilder text, long value, string resultType)
    {
        long[] values = [value + 1, 1 + value, value - 1, 1 - value, value * Multiplier, Multiplier * value];
        for (var i = 0; i < values.Length; i++)
        {
            _ = text.Append((char)('a' + i)).Append('=').Append(resultType).Append(':')
                .Append(values[i].ToString(CultureInfo.InvariantCulture)).Append(';');
        }

        _ = text.Append('\n');
    }
}
