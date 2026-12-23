// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks compound filters combining arithmetic with other predicate kinds.</summary>
public sealed class SqlArithmeticBooleanTests
{
    /// <summary>Arithmetic comparisons combine with Boolean and text predicates under SQL null logic.</summary>
    /// <param name="predicate">Filter applied to the input rows.</param>
    /// <param name="expected">Expected rendered count.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("a + b >= 5 AND flag", "n=Int64:1;\n")]
    [Arguments("a + b >= 5 OR flag", "n=Int64:6;\n")]
    [Arguments("NOT (a + b >= 5) AND s LIKE 'a%'", "n=Int64:2;\n")]
    [Arguments("a * 2 > b AND (flag OR s LIKE 'b%')", "n=Int64:2;\n")]
    [Arguments("NOT (a - b > 0 OR flag)", "n=Int64:1;\n")]
    [Arguments("a + b >= 5 AND (s = 'apple' OR flag IS NULL)", "n=Int64:2;\n")]
    [Arguments("a + 1 >= b - 1 AND b IS NOT NULL", "n=Int64:6;\n")]
    [Arguments("NOT (a + b > 4 AND flag)", "n=Int64:5;\n")]
    public async Task CompoundFilters(string predicate, string expected)
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE t (a INTEGER, b INTEGER, flag BOOLEAN, s VARCHAR)", CancellationToken.None);
        _ = await database.ExecuteSqlAsync(
            "INSERT INTO t VALUES (1,2,true,'apple'),(2,3,false,'apple'),(3,2,true,'beta'),"
            + "(4,1,NULL,'banana'),(NULL,2,true,'apple'),(5,NULL,false,'beta'),"
            + "(0,0,NULL,NULL),(-1,1,true,'alpha')", CancellationToken.None);
        var actual = await SqlVectorizedFixture.AssertEquivalentAsync(
            database,
            $"SELECT COUNT(*) AS n FROM t WHERE {predicate}",
            SqlVectorizedFixture.FilteredAggregate);
        await Assert.That(actual).IsEqualTo(expected);
    }
}
