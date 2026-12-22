// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB.Tests;

/// <summary>Checks nullable integer column comparisons across row and vector execution.</summary>
public sealed class SqlVectorPairIntegerTests
{
    /// <summary>Number of rows in one repeating input pattern.</summary>
    private const int PatternLength = 8;

    /// <summary>Additional rows beyond one vector batch.</summary>
    private const int ExtraRows = 13;

    /// <summary>Pattern position where the left operand is greater.</summary>
    private const int GreaterPosition = 2;

    /// <summary>Pattern position where only the left operand is null.</summary>
    private const int LeftNullPosition = 3;

    /// <summary>Pattern position where both operands are null.</summary>
    private const int BothNullPosition = 5;

    /// <summary>Second pattern position with equal operands.</summary>
    private const int SecondEqualPosition = 6;

    /// <summary>Second pattern position with a smaller left operand.</summary>
    private const int SecondLessPosition = 7;

    /// <summary>All comparison operators agree for INTEGER and mixed INTEGER/BIGINT operands, including negation.</summary>
    /// <param name="op">SQL comparison operator.</param>
    /// <param name="equal">Whether equal values match.</param>
    /// <param name="less">Whether a smaller left value matches.</param>
    /// <param name="greater">Whether a larger left value matches.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("=", true, false, false)]
    [Arguments("!=", false, true, true)]
    [Arguments("<>", false, true, true)]
    [Arguments("<", false, true, false)]
    [Arguments(">", false, false, true)]
    [Arguments("<=", true, true, false)]
    [Arguments(">=", true, false, true)]
    public async Task ColumnComparisonsMatchRowEngine(string op, bool equal, bool less, bool greater)
    {
        const int rows = SqlVectorizedScan.Capacity + ExtraRows;
        var db = await CreateAsync(rows);
        var matches = 0;
        var valid = 0;
        for (var i = 0; i < rows; i++)
        {
            switch (i % PatternLength)
            {
                case 0 or SecondEqualPosition:
                {
                    valid++;
                    matches += equal ? 1 : 0;
                    break;
                }

                case 1 or SecondLessPosition:
                {
                    valid++;
                    matches += less ? 1 : 0;
                    break;
                }

                case GreaterPosition:
                {
                    valid++;
                    matches += greater ? 1 : 0;
                    break;
                }
            }
        }

        foreach (var right in new[] { "b", "wide" })
        {
            await AssertCountAsync(db, $"a {op} {right}", matches);
            await AssertCountAsync(db, $"NOT (a {op} {right})", valid - matches);
        }
    }

    /// <summary>Self-comparison excludes nulls and all-null operands remain unknown, including under NOT.</summary>
    /// <param name="op">SQL comparison operator.</param>
    /// <param name="matchesSelf">Whether equal values satisfy the operator.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("=", true)]
    [Arguments("!=", false)]
    [Arguments("<>", false)]
    [Arguments("<", false)]
    [Arguments(">", false)]
    [Arguments("<=", true)]
    [Arguments(">=", true)]
    public async Task SelfAndNullComparisonsMatchRowEngine(string op, bool matchesSelf)
    {
        const int rows = SqlVectorizedScan.Capacity + ExtraRows;
        var db = await CreateAsync(rows);
        var nonNull = 0;
        for (var i = 0; i < rows; i++)
        {
            if (i % PatternLength is not (LeftNullPosition or BothNullPosition))
            {
                nonNull++;
            }
        }

        await AssertCountAsync(db, $"a {op} a", matchesSelf ? nonNull : 0);
        await AssertCountAsync(db, $"NOT (a {op} a)", matchesSelf ? 0 : nonNull);
        await AssertCountAsync(db, $"a {op} n", 0);
        await AssertCountAsync(db, $"NOT (a {op} n)", 0);
    }

    /// <summary>Builds a repeated mix of equal, ordered and independently null operands.</summary>
    /// <param name="rows">Number of input rows.</param>
    /// <returns>Database containing the test table.</returns>
    private static async Task<Database> CreateAsync(int rows)
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (a INTEGER, b INTEGER, wide BIGINT, n INTEGER)", CancellationToken.None);
        var count = rows.ToString(CultureInfo.InvariantCulture);
        _ = await db.ExecuteSqlAsync(
            "INSERT INTO t SELECT CASE WHEN i % 8 IN (3, 5) THEN NULL WHEN i % 8 = 2 THEN 2 ELSE 1 END, "
            + "CASE WHEN i % 8 IN (4, 5) THEN NULL WHEN i % 8 IN (1, 7) THEN 2 ELSE 1 END, "
            + "CASE WHEN i % 8 IN (4, 5) THEN NULL WHEN i % 8 IN (1, 7) THEN 2 ELSE 1 END AS wide, NULL AS n "
            + $"FROM range({count}) r(i)", CancellationToken.None);
        return db;
    }

    /// <summary>Checks all execution modes, the lowering plan, and an independently calculated count.</summary>
    /// <param name="db">Test database.</param>
    /// <param name="predicate">Comparison predicate.</param>
    /// <param name="expected">Expected count of rows where the predicate is true.</param>
    /// <returns>Test completion.</returns>
    private static async Task AssertCountAsync(Database db, string predicate, int expected)
    {
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(
            db,
            $"SELECT COUNT(*) AS c FROM t WHERE {predicate}",
            SqlVectorizedFixture.FilteredAggregate);
        await Assert.That(result).IsEqualTo($"c=Int64:{expected.ToString(CultureInfo.InvariantCulture)};\n");
    }
}
