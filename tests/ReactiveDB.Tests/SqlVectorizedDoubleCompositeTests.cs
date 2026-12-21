// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks vectorized grouping on composite keys containing doubles.</summary>
public sealed class SqlVectorizedDoubleCompositeTests
{
    /// <summary>Checks key order, mixed types, nulls and filtered grouping against the row path.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MixedKeysAndNulls()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (d DOUBLE, k INTEGER, g BIGINT, s VARCHAR, v INTEGER)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync(
            "INSERT INTO t VALUES (1.5,1,4294967296,'a',1),(1.5,1,4294967296,'a',2),"
            + "(1.5,2,4294967296,'a',3),(2.5,1,4294967296,'a',4),"
            + "(NULL,1,4294967296,'a',5),(1.5,NULL,4294967296,'a',6),"
            + "(1.5,1,NULL,'a',7),(1.5,1,4294967296,NULL,8)", CancellationToken.None);

        const int expectedGroups = 7;
        var first = await SqlVectorizedFixture.AssertEquivalentAsync(db, "SELECT d,k,g,s,COUNT(*) AS c FROM t GROUP BY d,k,g,s", SqlVectorizedFixture.Grouped);
        await Assert.That(first.Split('\n', StringSplitOptions.RemoveEmptyEntries).Length).IsEqualTo(expectedGroups);
        await Assert.That(first.Contains("d=Double:1.5;k=Int32:1;g=Int64:4294967296;s=String:a;c=Int64:2;", StringComparison.Ordinal)).IsTrue();
        await Assert.That(first.Contains("d=:;k=Int32:1;g=Int64:4294967296;s=String:a;c=Int64:1;", StringComparison.Ordinal)).IsTrue();
        await Assert.That(first.Contains("d=Double:1.5;k=:;g=Int64:4294967296;s=String:a;c=Int64:1;", StringComparison.Ordinal)).IsTrue();
        await Assert.That(first.Contains("d=Double:1.5;k=Int32:1;g=:;s=String:a;c=Int64:1;", StringComparison.Ordinal)).IsTrue();
        await Assert.That(first.Contains("d=Double:1.5;k=Int32:1;g=Int64:4294967296;s=:;c=Int64:1;", StringComparison.Ordinal)).IsTrue();

        var reordered = await SqlVectorizedFixture.AssertEquivalentAsync(db, "SELECT s,g,k,d,COUNT(*) AS c FROM t GROUP BY s,g,k,d", SqlVectorizedFixture.Grouped);
        await Assert.That(reordered.Split('\n', StringSplitOptions.RemoveEmptyEntries).Length).IsEqualTo(expectedGroups);
        await Assert.That(reordered.Contains("s=String:a;g=Int64:4294967296;k=Int32:1;d=Double:1.5;c=Int64:2;", StringComparison.Ordinal)).IsTrue();

        const int expectedFilteredGroups = 6;
        var filtered = await SqlVectorizedFixture.AssertEquivalentAsync(db, "SELECT k,d,s,g,COUNT(*) AS c FROM t WHERE v > 2 GROUP BY k,d,s,g", SqlVectorizedFixture.FilteredGrouped);
        await Assert.That(filtered.Split('\n', StringSplitOptions.RemoveEmptyEntries).Length).IsEqualTo(expectedFilteredGroups);
        await Assert.That(filtered.Contains("k=Int32:2;d=Double:1.5;s=String:a;g=Int64:4294967296;c=Int64:1;", StringComparison.Ordinal)).IsTrue();
    }

    /// <summary>Checks repeated keys across vector batches and a group first seen in a later batch.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CompositeKeysAcrossBatches()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (id INTEGER, d DOUBLE, k INTEGER, g BIGINT, s VARCHAR)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync(
            "INSERT INTO t SELECT i, CASE WHEN i >= 4096 AND i % 10 = 0 THEN 9.5 WHEN i % 7 = 0 THEN NULL ELSE 1.5 END, "
            + "CASE WHEN i >= 4096 AND i % 10 = 0 THEN 99 ELSE i % 2 END, "
            + "CASE WHEN i >= 4096 AND i % 10 = 0 THEN 4294967296 WHEN i % 11 = 0 THEN NULL ELSE i % 3 END, "
            + "CASE WHEN i >= 4096 AND i % 10 = 0 THEN 'late' WHEN i % 5 = 0 THEN NULL ELSE 'other' END FROM range(5000) r(i)",
            CancellationToken.None);

        const string select = "SELECT d,k,g,s,COUNT(*) AS c FROM t";
        const string group = " GROUP BY d,k,g,s";
        var all = await SqlVectorizedFixture.AssertEquivalentAsync(db, select + group, SqlVectorizedFixture.Grouped);
        await Assert.That(all.StartsWith('!')).IsFalse();
        await Assert.That(all.Contains("d=Double:9.5;k=Int32:99;g=Int64:4294967296;s=String:late;c=Int64:90;", StringComparison.Ordinal)).IsTrue();
        var filtered = await SqlVectorizedFixture.AssertEquivalentAsync(db, $"{select} WHERE k = 99{group}", SqlVectorizedFixture.FilteredGrouped);
        await Assert.That(filtered).IsEqualTo("d=Double:9.5;k=Int32:99;g=Int64:4294967296;s=String:late;c=Int64:90;\n");
    }
}
