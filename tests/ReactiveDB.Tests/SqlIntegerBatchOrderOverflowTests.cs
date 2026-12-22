// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks checked integer arithmetic in hidden ordering keys.</summary>
public sealed class SqlIntegerBatchOrderOverflowTests
{
    /// <summary>Active overflowing keys fail in primary and secondary ordering positions.</summary>
    /// <param name="expression">Overflowing INTEGER expression.</param>
    /// <param name="secondary">Whether the expression is a secondary key.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("a + 1", false)]
    [Arguments("a - 1", false)]
    [Arguments("a * 2", false)]
    [Arguments("a + 1", true)]
    [Arguments("a - 1", true)]
    [Arguments("a * 2", true)]
    public async Task ActiveOverflow(string expression, bool secondary)
    {
        var db = await CreateAsync(expression);
        var order = secondary ? $"g, {expression}, id" : $"{expression}, id";
        foreach (var filter in new[] { string.Empty, " WHERE id >= 0" })
        {
            var plan = filter.Length == 0 ? "scan, sort, projection" : "scan, filter, sort, projection";
            var result = await SqlVectorizedFixture.AssertEquivalentAsync(db, $"SELECT id FROM t{filter} ORDER BY {order}", plan);
            await Assert.That(result).IsEqualTo("!OverflowException");
        }
    }

    /// <summary>Filtering an overflowing lane prevents its evaluation in either ordering position.</summary>
    /// <param name="expression">Overflowing INTEGER expression.</param>
    /// <param name="secondary">Whether the expression is a secondary key.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("a + 1", false)]
    [Arguments("a - 1", false)]
    [Arguments("a * 2", false)]
    [Arguments("a + 1", true)]
    [Arguments("a - 1", true)]
    [Arguments("a * 2", true)]
    public async Task FilteredOverflow(string expression, bool secondary)
    {
        var db = await CreateAsync(expression);
        var order = secondary ? $"g, {expression}, id" : $"{expression}, id";
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(
            db,
            $"SELECT id FROM t WHERE id = 1 ORDER BY {order}",
            "scan, filter, sort, projection");
        await Assert.That(result).IsEqualTo("id=Int32:1;\n");
    }

    /// <summary>Places the overflow after a complete batch and ties the preceding order key.</summary>
    /// <param name="expression">Operation selecting the appropriate signed boundary.</param>
    /// <returns>Database containing safe and overflowing lanes.</returns>
    private static async Task<Database> CreateAsync(string expression)
    {
        var db = new Database();
        var boundary = expression == "a - 1" ? "-2147483648" : "2147483647";
        const int extraRows = 3;
        var rows = (SqlVectorizedScan.Capacity + extraRows).ToString(System.Globalization.CultureInfo.InvariantCulture);
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (id INTEGER, a INTEGER, g INTEGER)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync(
            $"INSERT INTO t SELECT i, CASE WHEN i = {SqlVectorizedScan.Capacity} THEN {boundary} ELSE 1 END, 0 FROM range({rows}) r(i)",
            CancellationToken.None);
        return db;
    }
}
