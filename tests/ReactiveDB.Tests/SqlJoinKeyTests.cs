// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks null-safe and multi-column equijoins.</summary>
public sealed class SqlJoinKeyTests
{
    /// <summary>Compares natural and explicit composite keys with duplicates and partial nulls.</summary>
    /// <param name="join">Join syntax.</param>
    /// <returns>Test operation.</returns>
    [Test]
    [Arguments("NATURAL LEFT JOIN")]
    [Arguments("LEFT JOIN")]
    public async Task CompositeJoinCoalescesKeys(string join)
    {
        var constraint = join == "LEFT JOIN" ? " USING (id, region)" : string.Empty;
        var sql = "SELECT * FROM (VALUES (1, 'a', 1), (1, 'b', 2), (1, NULL, 3)) l(id, region, seq)"
            + $" {join} (VALUES ('a', 1, 4), ('a', 1, 5), (NULL, 1, 6)) r(region, id, amount){constraint} ORDER BY seq, amount";
        int?[] values = [4, 5, null, null];
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(values.Length);
        for (var index = 0; index < values.Length; index++)
        {
            await Assert.That(rows[index].Count).IsEqualTo(values.Length);
            await Assert.That(rows[index]["amount"]).IsEqualTo(values[index]);
            await Assert.That(rows[index]["id"]).IsEqualTo(1);
        }
    }

    /// <summary>Ordinary equality excludes nulls while null-safe equality joins all null pairs.</summary>
    /// <returns>Test operation.</returns>
    [Test]
    public async Task NullSafeHashMatchesNullsAndText()
    {
        const string sql = "SELECT a.x, b.y FROM (VALUES (NULL), ('x'), (NULL)) a(x)"
            + " JOIN (VALUES ('x'), (NULL), (NULL)) b(y) ON b.y IS NOT DISTINCT FROM a.x ORDER BY a.x";
        const int expected = 5;
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(expected);
        await Assert.That(rows[0]["x"]).IsEqualTo("x");
        await Assert.That(rows[^1]["y"]).IsNull();
    }

    /// <summary>Checks hash collisions between numeric and nonnumeric values.</summary>
    /// <param name="left">First literal.</param>
    /// <param name="right">Second literal.</param>
    /// <returns>Test operation.</returns>
    [Test]
    [Arguments("1", "TRUE")]
    [Arguments("TRUE", "1")]
    [Arguments("1", "4294967296")]
    public async Task CollidingKeysDoNotMatch(string left, string right)
    {
        var sql = $"SELECT * FROM (VALUES ({left}, 1)) a(x, y) JOIN (VALUES ({right}, 1)) b(x, y) USING (x, y)";
        await Assert.That(await new Database().Current.QuerySql(sql, CancellationToken.None).CountAsync()).IsEqualTo(0);
    }

    /// <summary>Rejects conflicting constraints and missing common keys.</summary>
    /// <param name="join">Invalid source clause.</param>
    /// <returns>Test operation.</returns>
    [Test]
    [Arguments("NATURAL JOIN range(3) b(j)")]
    [Arguments("NATURAL CROSS JOIN range(3) b(i)")]
    [Arguments("NATURAL JOIN range(3) b(i) USING (i)")]
    [Arguments("JOIN range(3) b(i) USING (i, I)")]
    public async Task InvalidKeyListThrows(string join)
    {
        var sql = $"SELECT * FROM range(3) a(i) {join}";
        await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
    }
}
