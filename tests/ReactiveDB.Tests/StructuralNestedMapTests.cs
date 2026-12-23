// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks recursive map promotion across SQL set operations.</summary>
public sealed class StructuralNestedMapTests
{
    /// <summary>Expected number of UNION ALL rows.</summary>
    private const int TwoRows = 2;

    /// <summary>Expected converted inner key.</summary>
    private const long InnerKey = 2;

    /// <summary>Expected converted nested value.</summary>
    private const double NestedValue = 3;

    /// <summary>Schema type column returned by DESCRIBE.</summary>
    private const string ColumnType = "column_type";

    /// <summary>Result map column.</summary>
    private const string MapColumn = "m";

    /// <summary>First branch containing nested narrow maps.</summary>
    private const string NarrowNested = "SELECT CAST(MAP([1], [MAP([2], [3])]) AS MAP(INTEGER, MAP(INTEGER, INTEGER))) AS m";

    /// <summary>Second branch containing nested wider maps.</summary>
    private const string WideNested = "SELECT CAST(MAP([1], [MAP([2], [3])]) AS MAP(BIGINT, MAP(BIGINT, DOUBLE))) AS m";

    /// <summary>First branch containing an integer list and a null map value.</summary>
    private const string NarrowList = "SELECT CAST(MAP([1,2], [[1,NULL], NULL]) AS MAP(INTEGER, INTEGER[])) AS m";

    /// <summary>Second branch containing a double list and a null map value.</summary>
    private const string WideList = "SELECT CAST(MAP([1,2], [[1,NULL], NULL]) AS MAP(BIGINT, DOUBLE[])) AS m";

    /// <summary>Retains nested map declarations and widens values on both branch orders.</summary>
    /// <param name="reverse">Whether to put the wide branch first.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task NestedMaps_UnionAll_ConvertsBothBranches(bool reverse)
    {
        var sql = reverse ? $"{WideNested} UNION ALL {NarrowNested}" : $"{NarrowNested} UNION ALL {WideNested}";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(TwoRows);
        foreach (var row in rows)
        {
            var outer = (SqlMap)row[MapColumn]!;
            await Assert.That(outer[0].Key).IsEqualTo(1L);
            var inner = (SqlMap)outer[0].Value!;
            await Assert.That(inner[0].Key).IsEqualTo(InnerKey);
            await Assert.That(inner[0].Value).IsEqualTo(NestedValue);
        }
    }

    /// <summary>Retains a recursive common map type even when both branches are empty.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EmptyBranches_PreserveNestedMapSchema()
    {
        var db = new Database();
        const string sql = $"CREATE TABLE result AS {NarrowNested} WHERE FALSE UNION ALL {WideNested} WHERE FALSE";
        _ = await db.ExecuteSqlAsync(sql, CancellationToken.None);
        var description = await db.Current.QuerySql("DESCRIBE result", CancellationToken.None).SingleAsync();
        await Assert.That(description[ColumnType]).IsEqualTo("MAP(BIGINT, MAP(BIGINT, DOUBLE))");
        var rows = await db.Current.QuerySql("SELECT m FROM result", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(0);
    }

    /// <summary>All-null branches retain their widened map and list declarations.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NullBranches_PreserveMapOfListsSchema()
    {
        var db = new Database();
        const string sql = "CREATE TABLE result AS SELECT CAST(NULL AS MAP(INTEGER, INTEGER[])) AS m "
            + "UNION ALL SELECT CAST(NULL AS MAP(BIGINT, DOUBLE[])) AS m";
        _ = await db.ExecuteSqlAsync(sql, CancellationToken.None);
        var description = await db.Current.QuerySql("DESCRIBE result", CancellationToken.None).SingleAsync();
        await Assert.That(description[ColumnType]).IsEqualTo("MAP(BIGINT, DOUBLE[])");
        var rows = await db.Current.QuerySql("SELECT m FROM result", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(TwoRows);
        await Assert.That(rows[0][MapColumn]).IsNull();
        await Assert.That(rows[1][MapColumn]).IsNull();
    }

    /// <summary>Compares recursively converted nested maps before applying set equality.</summary>
    /// <param name="operation">SQL set operator.</param>
    /// <param name="count">Expected result count.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("UNION", 1)]
    [Arguments("INTERSECT", 1)]
    [Arguments("EXCEPT", 0)]
    public async Task NestedMaps_SetEquality_UsesPromotedChildren(string operation, int count)
    {
        var sql = $"{NarrowNested} {operation} {WideNested}";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(count);
        if (count == 0)
        {
            return;
        }

        var outer = (SqlMap)rows[0][MapColumn]!;
        var inner = (SqlMap)outer[0].Value!;
        await Assert.That(outer[0].Key).IsEqualTo(1L);
        await Assert.That(inner[0].Key).IsEqualTo(InnerKey);
        await Assert.That(inner[0].Value).IsEqualTo(NestedValue);
    }

    /// <summary>Widens list elements and keys before comparing maps, preserving nested nulls.</summary>
    /// <param name="operation">SQL set operator.</param>
    /// <param name="count">Expected result count.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("UNION ALL", TwoRows)]
    [Arguments("UNION", 1)]
    [Arguments("INTERSECT", 1)]
    [Arguments("EXCEPT", 0)]
    public async Task MapOfLists_SetOperations_ConvertNestedElements(string operation, int count)
    {
        var sql = $"{NarrowList} {operation} {WideList}";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(count);
        foreach (var row in rows)
        {
            var map = (SqlMap)row[MapColumn]!;
            await Assert.That(map.Count).IsEqualTo(TwoRows);
            await Assert.That(map[0].Key).IsEqualTo(1L);
            await Assert.That(map[1].Key).IsEqualTo(InnerKey);
            var list = (IReadOnlyList<object?>)map[0].Value!;
            await Assert.That(list.Count).IsEqualTo(TwoRows);
            await Assert.That(list[0]).IsEqualTo(1D);
            await Assert.That(list[1]).IsNull();
            await Assert.That(map[1].Value).IsNull();
        }
    }
}
