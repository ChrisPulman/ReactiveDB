// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises grouped and standard UNPIVOT syntax.</summary>
public sealed class UnpivotGroupTests
{
    /// <summary>Label column.</summary>
    private const string Quarter = "quarter";

    /// <summary>First label.</summary>
    private const string First = "q1";

    /// <summary>Second label.</summary>
    private const string Second = "q2";

    /// <summary>Second value.</summary>
    private const int Two = 2;

    /// <summary>Third value.</summary>
    private const int Three = 3;

    /// <summary>Fourth value.</summary>
    private const int Four = 4;

    /// <summary>Retained identifier.</summary>
    private const int Seven = 7;

    /// <summary>Maps each source tuple to its named output tuple.</summary>
    /// <returns>Test task.</returns>
    [Test]
    public async Task SimplifiedGroups()
    {
        const string sql = "UNPIVOT (VALUES (7, 1, 2, 3, 4)) t(id, a, b, c, d) ON (a, b) AS q1, (c, d) AS q2 INTO NAME quarter VALUE x, y";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(Two);
        await Assert.That(rows[0]["id"]).IsEqualTo(Seven);
        await Assert.That(rows[0][Quarter]).IsEqualTo(First);
        await Assert.That(rows[0]["x"]).IsEqualTo(1);
        await Assert.That(rows[0]["y"]).IsEqualTo(Two);
        await Assert.That(rows[1][Quarter]).IsEqualTo(Second);
        await Assert.That(rows[1]["x"]).IsEqualTo(Three);
        await Assert.That(rows[1]["y"]).IsEqualTo(Four);
    }

    /// <summary>Excludes a group containing only null values by default.</summary>
    /// <returns>Test task.</returns>
    [Test]
    public async Task SimplifiedGroupsExcludeNulls()
    {
        const string sql = "UNPIVOT (VALUES (1, 2, NULL, NULL)) t(a, b, c, d) ON (a, b) AS q1, (c, d) AS q2 INTO NAME quarter VALUE x, y";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0][Quarter]).IsEqualTo(First);
        await Assert.That(rows[0]["x"]).IsEqualTo(1);
        await Assert.That(rows[0]["y"]).IsEqualTo(Two);
    }

    /// <summary>Includes null values in standard grouped syntax.</summary>
    /// <returns>Test task.</returns>
    [Test]
    public async Task StandardGroupsIncludeNulls()
    {
        const string sql = "FROM (VALUES (7, 1, NULL, NULL, NULL)) t(id, a, b, c, d) UNPIVOT INCLUDE NULLS ((x, y) FOR quarter IN ((a, b) AS q1, (c, d) AS q2))";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(Two);
        await Assert.That(rows[0]["id"]).IsEqualTo(Seven);
        await Assert.That(rows[0][Quarter]).IsEqualTo(First);
        await Assert.That(rows[0]["x"]).IsEqualTo(1);
        await Assert.That(rows[0]["y"]).IsNull();
        await Assert.That(rows[1][Quarter]).IsEqualTo(Second);
        await Assert.That(rows[1]["x"]).IsNull();
        await Assert.That(rows[1]["y"]).IsNull();
    }

    /// <summary>Supports standard single-value syntax and source aliases.</summary>
    /// <returns>Test task.</returns>
    [Test]
    public async Task StandardSingleValue()
    {
        const string sql = "FROM (VALUES (7, 1, 2)) t(id, a, b) UNPIVOT (amount FOR quarter IN (a AS q1, b AS q2))";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(Two);
        await Assert.That(rows[0]["id"]).IsEqualTo(Seven);
        await Assert.That(rows[0][Quarter]).IsEqualTo(First);
        await Assert.That(rows[0]["amount"]).IsEqualTo(1);
        await Assert.That(rows[1][Quarter]).IsEqualTo(Second);
        await Assert.That(rows[1]["amount"]).IsEqualTo(Two);
    }

    /// <summary>Rejects a simplified group whose width differs from the output width.</summary>
    /// <returns>Test task.</returns>
    [Test]
    public async Task SimplifiedRejectsUnequalWidths()
    {
        const string sql = "UNPIVOT (VALUES (1, 2, 3)) t(a, b, c) ON (a, b) AS q1, (c) AS q2 INTO NAME quarter VALUE x, y";
        await Assert.That(static async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
    }

    /// <summary>Rejects a standard group whose width differs from the output width.</summary>
    /// <returns>Test task.</returns>
    [Test]
    public async Task StandardRejectsUnequalWidths()
    {
        const string sql = "FROM (VALUES (1, 2, 3)) t(a, b, c) UNPIVOT ((x, y) FOR quarter IN ((a, b) AS q1, (c) AS q2))";
        await Assert.That(static async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
    }
}
