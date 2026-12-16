// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks grouping metadata and validates invalid set definitions before reading rows.</summary>
public sealed class GroupingFunctionTests
{
    /// <summary>Size of a pair.</summary>
    private const int Two = 2;

    /// <summary>First unsupported identifier width.</summary>
    private const int Wide = 64;

    /// <summary>Defaults to all keys in declaration order.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ImplicitArguments()
    {
        const string sql = "SELECT GROUPING_ID() AS gid, GROUPING() AS mask, GROUPING(a) + GROUPING(b) AS missing "
            + "FROM (VALUES (1, 2)) t(a, b) GROUP BY ROLLUP(a, b) ORDER BY gid";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        long[] ids = [0, 1, 3];
        await Assert.That(rows.Length).IsEqualTo(ids.Length);
        for (var index = 0; index < rows.Length; index++)
        {
            await Assert.That(rows[index]["gid"]).IsEqualTo(ids[index]);
            await Assert.That(rows[index]["mask"]).IsEqualTo(ids[index]);
            await Assert.That(rows[index]["missing"]).IsEqualTo((long)index);
        }
    }

    /// <summary>Checks grouping set products and computed expressions on mapped streams.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SingleScan()
    {
        var reads = 0;
        var source = Enumerable.Range(0, Two).ToAsyncEnumerable().Select(value =>
        {
            reads++;
            return value;
        });
        var columns = new Dictionary<string, Func<int, object?>> { ["i"] = static value => value };
        const string sql = "SELECT i % 2 AS parity, GROUPING(i % 2) AS level_id, COUNT(*) AS n FROM input "
            + "GROUP BY GROUPING SETS ((i % 2), ()), GROUPING SETS ((i), ()) ORDER BY level_id, parity";
        var rows = await source.QuerySql(sql, columns, CancellationToken.None).ToArrayAsync();
        const int groups = 7;
        await Assert.That(reads).IsEqualTo(Two);
        await Assert.That(rows.Length).IsEqualTo(groups);
        await Assert.That(rows[^1]["level_id"]).IsEqualTo(1L);
        await Assert.That(rows[^1]["n"]).IsEqualTo((long)Two);
    }

    /// <summary>Ordinary grouping never rolls up the supplied key.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task OrdinaryGroup()
    {
        const string sql = "SELECT GROUPING(i) AS mask FROM range(1) t(i) GROUP BY i";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["mask"]).IsEqualTo(0L);
    }

    /// <summary>Empty grouping alternatives each retain an independent grand total.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EmptySets()
    {
        const string sql = "SELECT COUNT(*) AS n FROM range(0) t(i) GROUP BY GROUPING SETS ((), ())";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(Two);
        await Assert.That(rows[0]["n"]).IsEqualTo(0L);
        await Assert.That(rows[1]["n"]).IsEqualTo(0L);
    }

    /// <summary>Rejects invalid terms, missing keys, filters and excessive expansion.</summary>
    /// <param name="sql">Malformed SQL.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT GROUPING() FROM range(1) t(i)")]
    [Arguments("SELECT GROUPING(z) FROM range(1) t(i) GROUP BY ROLLUP(i)")]
    [Arguments("SELECT GROUPING(i) FILTER (WHERE TRUE) FROM range(1) t(i) GROUP BY i")]
    [Arguments("SELECT COUNT(*) FROM range(1) t(i) GROUP BY GROUPING SETS ()")]
    [Arguments("SELECT COUNT(*) FROM range(1) t(i) GROUP BY ROLLUP(i) extra")]
    [Arguments("SELECT COUNT(*) FROM range(1) t(i) GROUP BY ROLLUP(CUBE(i))")]
    [Arguments("SELECT COUNT(*) FROM range(1) t(i) GROUP BY CUBE(a,b,c,d,e,f,g,h,i,j,k,l,m,n,o,p)")]
    public async Task InvalidClause(string sql) =>
        await Assert.That(() => new Database().Current.QuerySql(sql, CancellationToken.None)).Throws<FormatException>();

    /// <summary>Checks the nesting and mask width boundaries.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Limits()
    {
        var nested = $"SELECT COUNT(*) FROM range(1) t(i) GROUP BY {new string('(', Wide)}i{new string(')', Wide)}";
        var wide = $"SELECT GROUPING_ID({string.Join(',', Enumerable.Repeat("i", Wide))}) FROM range(1) t(i) GROUP BY i";
        await Assert.That(() => new Database().Current.QuerySql(nested, CancellationToken.None)).Throws<FormatException>();
        await Assert.That(() => new Database().Current.QuerySql(wide, CancellationToken.None)).Throws<FormatException>();
    }
}
