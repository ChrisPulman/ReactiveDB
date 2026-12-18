// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks grouped value promotion and null preservation.</summary>
public sealed class UnpivotShapeTests
{
    /// <summary>Promotes corresponding grouped positions through a prepared subquery.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task GroupedPromotion()
    {
        const string sql = "SELECT * FROM (UNPIVOT (VALUES (1::INTEGER,2::BIGINT,3::BIGINT,4::INTEGER)) t(a,b,c,d) ON (a,b),(c,d) INTO NAME label VALUE x,y)";
        const long second = 2;
        const long third = 3;
        const long fourth = 4;
        await GroupingAssertions.CheckAsync(sql, [["a_b", 1L, second], ["c_d", third, fourth]]);
    }

    /// <summary>Combines explicit and inferred source declarations.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task PartialDeclarations()
    {
        const string sql = "UNPIVOT (SELECT 1::INTEGER AS a, 1 + 1 AS b) ON a,b";
        const int second = 2;
        await GroupingAssertions.CheckAsync(sql, [["a", 1], ["b", second]]);
    }

    /// <summary>Retains bound types when no input rows exist.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EmptySchema()
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE wide (id INTEGER, a INTEGER, b BIGINT)", CancellationToken.None);
        var rows = await database.Current.QuerySql("DESCRIBE UNPIVOT wide ON a,b INTO NAME label VALUE amount", CancellationToken.None).ToArrayAsync();
        const int width = 3;
        await Assert.That(rows.Length).IsEqualTo(width);
        await Assert.That(rows[0]["column_name"]).IsEqualTo("id");
        await Assert.That(rows[1]["column_type"]).IsEqualTo("VARCHAR");
        await Assert.That(rows[2]["column_type"]).IsEqualTo("BIGINT");
    }

    /// <summary>Keeps incomplete tuples when null inclusion is requested.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task IncludeNulls()
    {
        const string sql = "SELECT * FROM (VALUES (1,NULL)) t(a,b) UNPIVOT INCLUDE NULLS (v FOR k IN (a,b))";
        await GroupingAssertions.CheckAsync(sql, [["a", 1], ["b", null]]);
    }
}
