// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks SQL three-valued logic in projected expressions.</summary>
public sealed class SqlBooleanValueTests
{
    /// <summary>Checks precedence, conditional outcomes, nested predicates and nulls.</summary>
    /// <param name="expression">Projected expression.</param>
    /// <param name="expected">Expected Boolean value or unknown.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("2 * 3 = 6", true)]
    [Arguments("NULL = 1", null)]
    [Arguments("NOT (1 = 2 OR NULL)", null)]
    [Arguments("TRUE OR FALSE AND FALSE", true)]
    [Arguments("(TRUE OR FALSE) AND FALSE", false)]
    [Arguments("1 IN (2, NULL)", null)]
    [Arguments("2 NOT BETWEEN 1 AND 3", false)]
    [Arguments("'sample' ILIKE 'S%'", true)]
    [Arguments("1 IS NOT NULL", true)]
    [Arguments("1 IS DISTINCT FROM NULL", true)]
    [Arguments("1 IS NOT DISTINCT FROM (1 + 0)", true)]
    [Arguments("COUNT(*) FILTER (WHERE TRUE) = 1", true)]
    [Arguments("CASE WHEN 1 IS NOT DISTINCT FROM 1 THEN TRUE END", true)]
    [Arguments("COALESCE(NULL = 1, 1 > 2)", false)]
    [Arguments("CASE WHEN FALSE THEN 1 = 2 ELSE 2 = 2 END", true)]
    [Arguments("CASE WHEN TRUE THEN NOT FALSE ELSE FALSE END", true)]
    [Arguments("CASE 1 = 2 WHEN FALSE THEN 1 < 2 END", true)]
    [Arguments("IF((FALSE OR TRUE), (NULL = 2) IS UNKNOWN, FALSE)", true)]
    [Arguments("IF(FALSE, TRUE, 1 < 2 AND FALSE)", false)]
    [Arguments("FALSE AND 1 // 0 = 0", false)]
    public async Task ProjectPredicate(string expression, bool? expected)
    {
        var sql = $"SELECT {expression} AS outcome";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That((bool?)row["outcome"]).IsEqualTo(expected);
    }

    /// <summary>Distinguishes an unaliased comparison from a table reference.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task UnaliasedDistinctComparison()
    {
        const string expression = "NULL IS NOT DISTINCT FROM NULL";
        var row = await new Database().Current.QuerySql($"SELECT {expression}", CancellationToken.None).SingleAsync();
        await Assert.That((bool)row[expression]!).IsTrue();
    }

    /// <summary>Projects Boolean expressions over finished reductions and aggregates conditional inputs.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task AggregatePredicates()
    {
        const string sql = "SELECT SUM(IF(i % 2 = 0, i, 0)) = 6 AS correct, COUNT(*) > 10 AS large FROM range(5) t(i)";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That((bool)row["correct"]!).IsTrue();
        await Assert.That((bool)row["large"]!).IsFalse();
    }

    /// <summary>Bounds nested conditional operands even inside predicates.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task ConditionalDepthIsBounded()
    {
        const int depth = 300;
        var nested = $"{string.Concat(Enumerable.Repeat("IF(", depth))}TRUE{string.Concat(Enumerable.Repeat(", TRUE, FALSE)", depth))}";
        var sql = $"SELECT {nested} AS result";
        await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync()).Throws<FormatException>();
    }
}
