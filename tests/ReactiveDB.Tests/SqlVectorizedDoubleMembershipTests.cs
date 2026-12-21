// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks vectorized DOUBLE membership against SQL scalar semantics.</summary>
public sealed class SqlVectorizedDoubleMembershipTests
{
    /// <summary>Compares lowered and row execution for literals, nonfinite values, duplicates and SQL nulls.</summary>
    /// <param name="predicate">Membership predicate.</param>
    /// <param name="expected">Expected matching row count.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("d IN (0, -0.0, 0e0)", 2)]
    [Arguments("d IN (-1.25, 2.5e0, 1e300)", 3)]
    [Arguments("d NOT IN (0, 2.5)", 7)]
    [Arguments("d IN (CAST('NaN' AS DOUBLE), CAST('Infinity' AS DOUBLE), CAST('-Infinity' AS DOUBLE))", 3)]
    [Arguments("d NOT IN (CAST('NaN' AS DOUBLE))", 9)]
    [Arguments("d IN (1e300, NULL)", 1)]
    [Arguments("d NOT IN (1e300, NULL)", 0)]
    [Arguments("d IN (NULL)", 0)]
    [Arguments("d NOT IN (NULL)", 0)]
    public async Task MembershipMatchesExpectedRows(string predicate, int expected)
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE t (id INTEGER, d DOUBLE)", CancellationToken.None);
        _ = await database.ExecuteSqlAsync(
            "INSERT INTO t VALUES (0,NULL), (1,0.0), (2,-0.0), (3,-1.25), (4,2.5), (5,1e300), "
            + "(6,CAST('Infinity' AS DOUBLE)), (7,CAST('-Infinity' AS DOUBLE)), (8,CAST('NaN' AS DOUBLE)), "
            + "(9,1.0), (10,1.0000000000000002)",
            CancellationToken.None);
        var sql = $"SELECT COUNT(*) AS c FROM t WHERE {predicate}";
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(database, sql, SqlVectorizedFixture.FilteredAggregate);
        var expectedText = string.Create(System.Globalization.CultureInfo.InvariantCulture, $"c=Int64:{expected};\n");
        await Assert.That(result).IsEqualTo(expectedText);
    }

    /// <summary>Membership remains equivalent over several scan batches and combined nullable predicates.</summary>
    /// <param name="predicate">Filter using DOUBLE membership.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("d IN (-1.25, 0, 2.5e0) AND k = 1")]
    [Arguments("d NOT IN (1e0, 2.5) OR d IS NULL")]
    [Arguments("d IN (1.0000000000000002, 1.0, NULL)")]
    [Arguments("d NOT IN (CAST('Infinity' AS DOUBLE), NULL)")]
    public async Task MembershipAcrossBatchesMatchesRowEngine(string predicate)
    {
        const int rowCount = 4099;
        var database = await SqlVectorizedFixture.CreateAsync(rowCount);
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(
            database,
            $"SELECT COUNT(*) AS c FROM t WHERE {predicate}",
            SqlVectorizedFixture.FilteredAggregate);
        await Assert.That(result.StartsWith('!')).IsFalse();
    }
}
