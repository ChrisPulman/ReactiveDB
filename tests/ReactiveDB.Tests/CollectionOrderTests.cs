// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks list ordering and set operation declarations without sampled values.</summary>
public sealed class CollectionOrderTests
{
    /// <summary>Expected variable-length long list declaration.</summary>
    private const string LongList = "BIGINT[]";

    /// <summary>Distinct item count.</summary>
    private const int DistinctCount = 2;

    /// <summary>Largest input item.</summary>
    private const long Largest = 3;

    /// <summary>Position of the smallest input item.</summary>
    private const long SmallestPosition = 2;

    /// <summary>Retains declarations for empty and all-null fixed-array sources.</summary>
    /// <param name="expression">Operation applied to the fixed array.</param>
    /// <param name="expected">Expected output declaration.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("list_sort(v)", LongList)]
    [Arguments("list_reverse_sort(v)", LongList)]
    [Arguments("list_distinct(v)", LongList)]
    [Arguments("list_grade_up(v)", LongList)]
    [Arguments("list_unique(v)", "INTEGER")]
    public async Task EmptyAndNullSourcesDeclareTypes(string expression, string expected)
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE src(v BIGINT[3])", CancellationToken.None);
        _ = await database.ExecuteSqlAsync($"CREATE TABLE empty_result AS SELECT {expression} AS result FROM src", CancellationToken.None);
        _ = await database.ExecuteSqlAsync("INSERT INTO src VALUES (NULL)", CancellationToken.None);
        _ = await database.ExecuteSqlAsync($"CREATE TABLE null_result AS SELECT {expression} AS result FROM src", CancellationToken.None);
        foreach (var table in new[] { "empty_result", "null_result" })
        {
            var column = await database.Current.QuerySql($"SELECT type FROM pragma_table_info('{table}') WHERE cid = 0", CancellationToken.None).SingleAsync();
            await Assert.That(column["type"]).IsEqualTo(expected);
        }

        var emptyRows = await database.Current.QuerySql("SELECT result FROM empty_result", CancellationToken.None).ToArrayAsync();
        await Assert.That(emptyRows).IsEmpty();
        var nullRow = await database.Current.QuerySql("SELECT result FROM null_result", CancellationToken.None).SingleAsync();
        await Assert.That(nullRow["result"]).IsNull();
    }

    /// <summary>Metadata propagation leaves ordering, positions and distinct values intact.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ActualValuesRetainSemantics()
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE src(v BIGINT[3])", CancellationToken.None);
        _ = await database.ExecuteSqlAsync("INSERT INTO src VALUES ([3,1,3])", CancellationToken.None);
        const string sql = "SELECT list_sort(v)[1] AS smallest, list_reverse_sort(v)[1] AS largest, "
            + "list_grade_up(v)[1] AS position, list_unique(v) AS count, len(list_distinct(v)) AS length FROM src";
        var row = await database.Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["smallest"]).IsEqualTo(1L);
        await Assert.That(row["largest"]).IsEqualTo(Largest);
        await Assert.That(row["position"]).IsEqualTo(SmallestPosition);
        await Assert.That(row["count"]).IsEqualTo(DistinctCount);
        await Assert.That(row["length"]).IsEqualTo((long)DistinctCount);
    }
}
