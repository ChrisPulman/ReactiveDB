// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks range predicates with column bounds across SQL execution paths.</summary>
public sealed class SqlVectorPairRangeTests
{
    /// <summary>Rows containing inclusive endpoints, reversed bounds, and null operands.</summary>
    private const string Rows = "INSERT INTO t VALUES "
        + "(2,1,2.5,3,0,NULL,'x'), (1,1,1.0,3,0,NULL,'x'), (3,1,3.5,3,0,NULL,'x'), "
        + "(0,1,-0.5,3,0,NULL,'x'), (4,1,4.5,3,0,NULL,'x'), (NULL,1,2.0,3,0,NULL,'x'), "
        + "(2,NULL,2.0,3,0,NULL,'x'), (4,NULL,4.0,3,0,NULL,'x'), (0,1,0.0,NULL,0,NULL,'x'), "
        + "(2,1,2.0,NULL,0,NULL,'x'), (2,3,2.0,1,0,NULL,'x')";

    /// <summary>Checks inclusive ranges and three-valued negation with column and literal bounds.</summary>
    /// <param name="predicate">Predicate applied to the input rows.</param>
    /// <param name="expected">Expected number of selected rows.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("a BETWEEN b AND k", 3)]
    [Arguments("a NOT BETWEEN b AND k", 5)]
    [Arguments("NOT (a BETWEEN b AND k)", 5)]
    [Arguments("a BETWEEN -1 AND k", 5)]
    [Arguments("a NOT BETWEEN -1 AND k", 3)]
    [Arguments("a BETWEEN b AND 3", 4)]
    [Arguments("a NOT BETWEEN b AND 3", 5)]
    [Arguments("a BETWEEN n AND k", 0)]
    [Arguments("a NOT BETWEEN n AND k", 3)]
    [Arguments("d BETWEEN b AND k", 3)]
    [Arguments("d NOT BETWEEN b AND k", 6)]
    [Arguments("(a BETWEEN b AND k) OR a IS NULL", 4)]
    [Arguments("(a NOT BETWEEN b AND k) AND a IS NOT NULL", 5)]
    [Arguments("NOT (NOT (a BETWEEN b AND k))", 3)]
    public async Task ColumnBoundsMatchRowEngine(string predicate, int expected)
    {
        var database = await SqlVectorizedFixture.CreateAsync(0);
        _ = await database.ExecuteSqlAsync(Rows, CancellationToken.None);
        var sql = $"SELECT COUNT(*) AS n FROM t WHERE {predicate}";
        var rendered = await SqlVectorizedFixture.AssertEquivalentAsync(database, sql, SqlVectorizedFixture.FilteredAggregate);
        await Assert.That(rendered.StartsWith('!')).IsFalse();
        var rows = await database.Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(Convert.ToInt64(rows[0]["n"])).IsEqualTo((long)expected);
    }

    /// <summary>Exercises column ranges over multiple batches and a partial trailing batch.</summary>
    /// <param name="predicate">Predicate applied to generated rows.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("a BETWEEN b AND k")]
    [Arguments("a NOT BETWEEN b AND k")]
    [Arguments("d BETWEEN -1.5 AND a")]
    [Arguments("NOT (d BETWEEN a AND k) OR n IS NOT NULL")]
    public async Task ColumnBoundsAcrossBatchesMatchRowEngine(string predicate)
    {
        const int rowCount = 2051;
        var database = await SqlVectorizedFixture.CreateAsync(rowCount);
        var rendered = await SqlVectorizedFixture.AssertEquivalentAsync(
            database,
            $"SELECT COUNT(*) AS n FROM t WHERE {predicate}",
            SqlVectorizedFixture.FilteredAggregate);
        await Assert.That(rendered.StartsWith('!')).IsFalse();
    }
}
