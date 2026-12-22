// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks nullable Boolean membership and interval filtering on every execution path.</summary>
public sealed class BooleanMembershipTests
{
    /// <summary>No rows satisfy unknown or false predicates.</summary>
    private const string Zero = "n=Int64:0;\n";

    /// <summary>One Boolean value occurs twice.</summary>
    private const string Two = "n=Int64:2;\n";

    /// <summary>Both non-null Boolean values occur four times.</summary>
    private const string Four = "n=Int64:4;\n";

    /// <summary>Checks three-valued membership and ordered Boolean interval predicates.</summary>
    /// <param name="predicate">Boolean filter.</param>
    /// <param name="expected">Independent expected count.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("b IN (TRUE)", Two)]
    [Arguments("b NOT IN (TRUE)", Two)]
    [Arguments("b IN (FALSE,TRUE,FALSE)", Four)]
    [Arguments("b NOT IN (FALSE,TRUE)", Zero)]
    [Arguments("b IN (TRUE,NULL)", Two)]
    [Arguments("b NOT IN (TRUE,NULL)", Zero)]
    [Arguments("b IN (NULL,NULL)", Zero)]
    [Arguments("b NOT IN (NULL,NULL)", Zero)]
    [Arguments("b BETWEEN FALSE AND TRUE", Four)]
    [Arguments("b BETWEEN TRUE AND TRUE", Two)]
    [Arguments("b BETWEEN FALSE AND FALSE", Two)]
    [Arguments("b BETWEEN TRUE AND FALSE", Zero)]
    [Arguments("b NOT BETWEEN TRUE AND TRUE", Two)]
    [Arguments("b BETWEEN NULL AND TRUE", Zero)]
    [Arguments("b NOT BETWEEN NULL AND FALSE", Two)]
    public async Task FilterMatchesThreeValuedOracle(string predicate, string expected)
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE t(b BOOLEAN)", CancellationToken.None);
        _ = await database.ExecuteSqlAsync("INSERT INTO t VALUES (FALSE),(TRUE),(NULL),(FALSE),(TRUE),(NULL)", CancellationToken.None);
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(
            database,
            $"SELECT COUNT(*) AS n FROM t WHERE {predicate}",
            SqlVectorizedFixture.FilteredAggregate);
        await Assert.That(result.StartsWith('!')).IsFalse();
        await Assert.That(result).IsEqualTo(expected);
    }

    /// <summary>Projects unknown membership results separately from rejected rows.</summary>
    /// <param name="expression">Nullable Boolean expression.</param>
    /// <param name="expected">Expected truth value.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("FALSE IN (TRUE,NULL)", null)]
    [Arguments("FALSE NOT IN (TRUE,NULL)", null)]
    [Arguments("TRUE IN (TRUE,NULL)", true)]
    [Arguments("NULL IN (TRUE,FALSE)", null)]
    [Arguments("FALSE BETWEEN NULL AND TRUE", null)]
    [Arguments("TRUE NOT BETWEEN NULL AND FALSE", true)]
    public async Task UnknownRemainsNull(string expression, bool? expected)
    {
        var row = await new Database().Current.QuerySql($"SELECT {expression} AS result", CancellationToken.None).SingleAsync();
        await Assert.That((bool?)row["result"]).IsEqualTo(expected);
    }
}
