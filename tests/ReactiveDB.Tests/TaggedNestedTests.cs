// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks recursive widening of tagged UNION members.</summary>
public sealed class TaggedNestedTests
{
    /// <summary>Promoted shared value from the first operand.</summary>
    private const long FirstShared = 7L;

    /// <summary>Shared value from the second operand.</summary>
    private const long SecondShared = 9L;

    /// <summary>Value belonging to the right-only inner tag.</summary>
    private const double RightValue = 1.5D;

    /// <summary>Shared outer tag.</summary>
    private const string Branch = "branch";

    /// <summary>Result type combines the outer and inner tag sets recursively.</summary>
    private const string ResultType = "UNION(branch UNION(shared BIGINT, left_tag VARCHAR, right_tag DOUBLE), left_outer BOOLEAN, right_outer INTEGER)";

    /// <summary>Expected outer member names in row order.</summary>
    private static readonly string?[] Outer = [Branch, Branch, "left_outer", Branch, Branch, "right_outer"];

    /// <summary>Expected nested member names in row order.</summary>
    private static readonly string?[] Inner = ["shared", "left_tag", null, "shared", "right_tag", null];

    /// <summary>Expected promoted shared values.</summary>
    private static readonly object?[] Shared = [FirstShared, null, null, SecondShared, null, null];

    /// <summary>Expected left-only values.</summary>
    private static readonly object?[] Left = [null, "left", null, null, null, null];

    /// <summary>Expected right-only values.</summary>
    private static readonly object?[] Right = [null, null, null, null, RightValue, null];

    /// <summary>Promotes shared nested tags and preserves inactive inner members as null.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task UnionAllWidensNestedTags()
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync("CREATE TABLE left_side (id INTEGER, u UNION(branch UNION(shared INTEGER, left_tag VARCHAR), left_outer BOOLEAN))", token);
        _ = await db.ExecuteSqlAsync("CREATE TABLE right_side (id INTEGER, u UNION(branch UNION(shared BIGINT, right_tag DOUBLE), right_outer INTEGER))", token);
        _ = await db.ExecuteSqlAsync(
            "INSERT INTO left_side VALUES (1, union_value(branch := union_value(shared := 7))), "
            + "(2, union_value(branch := union_value(left_tag := 'left'))), (3, union_value(left_outer := true))", token);
        _ = await db.ExecuteSqlAsync(
            "INSERT INTO right_side VALUES (4, union_value(branch := union_value(shared := 9))), "
            + "(5, union_value(branch := union_value(right_tag := 1.5))), (6, union_value(right_outer := 1))", token);
        _ = await db.ExecuteSqlAsync("CREATE TABLE combined AS SELECT id, u FROM left_side UNION ALL SELECT id, u FROM right_side", token);

        var metadata = await db.Current.QuerySql("SELECT type FROM pragma_table_info('combined') WHERE name = 'u'", token).SingleAsync();
        await Assert.That(metadata["type"]).IsEqualTo(ResultType);
        const string sql = "SELECT id, union_tag(u) AS outer_tag, union_tag(union_extract(u,'branch')) AS inner_tag, "
            + "union_extract(union_extract(u,'branch'),'shared') AS shared_value, "
            + "union_extract(union_extract(u,'branch'),'left_tag') AS left_value, "
            + "union_extract(union_extract(u,'branch'),'right_tag') AS right_value FROM combined ORDER BY id";
        var rows = await db.Current.QuerySql(sql, token).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(Outer.Length);
        for (var index = 0; index < rows.Length; index++)
        {
            await Assert.That(rows[index]["outer_tag"]).IsEqualTo(Outer[index]);
            await Assert.That(rows[index]["inner_tag"]).IsEqualTo(Inner[index]);
            await Assert.That(rows[index]["shared_value"]).IsEqualTo(Shared[index]);
            await Assert.That(rows[index]["left_value"]).IsEqualTo(Left[index]);
            await Assert.That(rows[index]["right_value"]).IsEqualTo(Right[index]);
        }
    }
}
