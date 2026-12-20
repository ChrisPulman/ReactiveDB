// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks empty grouped inputs and all-null composite keys across execution engines.</summary>
public sealed class SqlVectorizedEmptyKeysTests
{
    /// <summary>Empty input and a data-dependent filter with no matches produce no groups.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EmptyInputAndNoMatchingRowsProduceNoGroups()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (k INTEGER, s VARCHAR, v VARCHAR, a INTEGER)", CancellationToken.None);
        const string Selection = "SELECT k, s, COUNT(*) AS rows, COUNT(v) AS c, COUNT(DISTINCT v) AS d, MIN(v) AS lo, MAX(v) AS hi FROM t";
        const string Grouping = " GROUP BY k, s";
        var empty = await SqlVectorizedFixture.AssertEquivalentAsync(db, Selection + Grouping, SqlVectorizedFixture.Grouped);
        await Assert.That(empty).IsEqualTo(string.Empty);

        _ = await db.ExecuteSqlAsync("INSERT INTO t VALUES (NULL, NULL, 'b', 1), (1, 'x', NULL, 2)", CancellationToken.None);
        var filtered = await SqlVectorizedFixture.AssertEquivalentAsync(db, $"{Selection} WHERE a > 99{Grouping}", SqlVectorizedFixture.FilteredGrouped);
        await Assert.That(filtered).IsEqualTo(string.Empty);
    }

    /// <summary>Rows with null components form one composite group and retain aggregate null semantics.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task AllNullCompositeKeysFormOneGroup()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (k INTEGER, s VARCHAR, v VARCHAR)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("INSERT INTO t VALUES (NULL, NULL, 'b'), (NULL, NULL, NULL), (NULL, NULL, 'a'), (NULL, NULL, 'b')", CancellationToken.None);
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(
            db,
            "SELECT k, s, COUNT(*) AS rows, COUNT(v) AS c, COUNT(DISTINCT v) AS d, MIN(v) AS lo, MAX(v) AS hi FROM t GROUP BY k, s",
            SqlVectorizedFixture.Grouped);
        await Assert.That(result).IsEqualTo("k=:;s=:;rows=Int64:4;c=Int64:3;d=Int64:2;lo=String:a;hi=String:b;\n");
    }
}
