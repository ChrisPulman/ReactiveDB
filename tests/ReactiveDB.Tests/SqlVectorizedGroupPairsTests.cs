// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks vectorized grouping on pairs of integral columns.</summary>
public sealed class SqlVectorizedGroupPairsTests
{
    /// <summary>Checks integral key widths, both key orders, null combinations and reductions.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task IntegralPairsPreserveNullsAndAggregates()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (a INTEGER, b BIGINT, c INTEGER, d BIGINT, v INTEGER)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync(
            "INSERT INTO t VALUES (1, 5000000000, 2, 6000000000, 10), (1, 5000000000, 2, 6000000000, NULL), "
            + "(1, NULL, NULL, 6000000000, -5), (NULL, 5000000000, 2, NULL, 7), "
            + "(NULL, NULL, NULL, NULL, NULL), (NULL, NULL, NULL, NULL, NULL), (0, 0, 0, 0, 0)",
            CancellationToken.None);

        const string intZero = "Int32:0";
        const string bigZero = "Int64:0";
        var a = ("a", "Int32:1", intZero, "-5");
        var b = ("b", "Int64:5000000000", bigZero, "7");
        await CheckPairsAsync(db, a, b);
        await CheckPairsAsync(db, b, a);
        await CheckPairsAsync(db, a, ("c", "Int32:2", intZero, "7"));
        await CheckPairsAsync(db, b, ("d", "Int64:6000000000", bigZero, "-5"));
    }

    /// <summary>Checks one ordered pair and its independently calculated groups.</summary>
    /// <param name="db">Database containing the records.</param>
    /// <param name="left">First column, its rendered key, zero and sum.</param>
    /// <param name="right">Second column, its rendered key, zero and sum.</param>
    /// <returns>Test completion.</returns>
    private static async Task CheckPairsAsync(
        Database db,
        (string Name, string Value, string Zero, string Sum) left,
        (string Name, string Value, string Zero, string Sum) right)
    {
        var (first, firstValue, firstZero, firstOnlySum) = left;
        var (second, secondValue, secondZero, secondOnlySum) = right;
        var sql = $"SELECT {first} AS x, {second} AS y, COUNT(*) AS n, COUNT(v) AS c, SUM(v) AS s FROM t GROUP BY {first}, {second}";
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(db, sql, SqlVectorizedFixture.Grouped);
        string[] expected =
        [
            $"x={firstValue};y={secondValue};n=Int64:2;c=Int64:1;s=Decimal:10;",
            $"x={firstValue};y=:;n=Int64:1;c=Int64:1;s=Decimal:{firstOnlySum};",
            $"x=:;y={secondValue};n=Int64:1;c=Int64:1;s=Decimal:{secondOnlySum};",
            "x=:;y=:;n=Int64:2;c=Int64:0;s=:;",
            $"x={firstZero};y={secondZero};n=Int64:1;c=Int64:1;s=Decimal:0;",
        ];
        await Assert.That(result.Split('\n', StringSplitOptions.RemoveEmptyEntries)).IsEquivalentTo(expected);
    }
}
