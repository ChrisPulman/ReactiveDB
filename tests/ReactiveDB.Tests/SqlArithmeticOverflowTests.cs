// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks selection-sensitive integer overflow in SQL WHERE expressions.</summary>
public sealed class SqlArithmeticOverflowTests
{
    /// <summary>Expected filtered projection plan.</summary>
    private const string FilteredProjection = "scan, filter, projection";

    /// <summary>Expected overflow from the differential execution fixture.</summary>
    private const string Overflow = "!OverflowException";

    /// <summary>Projected identifier column.</summary>
    private const string IdColumn = "id";

    /// <summary>Skips the right operand when the left side determines the logical result.</summary>
    /// <param name="predicate">Short-circuiting predicate.</param>
    /// <param name="expected">Rendered selected identifiers.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("id <> 0 AND a + 1 > 0", "id=Int32:1;\nid=Int32:2;\n")]
    [Arguments("id = 0 OR a + 1 > 0", "id=Int32:1;\nid=Int32:0;\nid=Int32:2;\n")]
    public async Task SkippedRightOperand(string predicate, string expected)
    {
        var database = await CreateAsync();
        var sql = $"SELECT id FROM t WHERE {predicate}";
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(database, sql, FilteredProjection);
        await Assert.That(result).IsEqualTo(expected);
    }

    /// <summary>Reports overflow when the right operand is needed, including a null left operand.</summary>
    /// <param name="predicate">Predicate requiring the overflowing expression.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("id = 0 AND a + 1 > 0")]
    [Arguments("id <> 0 OR a + 1 > 0")]
    [Arguments("gate AND a + 1 > 0")]
    [Arguments("gate OR a + 1 > 0")]
    public async Task ActiveAndUnknownLeftOverflow(string predicate)
    {
        var database = await CreateAsync();
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(database, $"SELECT id FROM t WHERE {predicate}", FilteredProjection);
        await Assert.That(result).IsEqualTo(Overflow);
    }

    /// <summary>Applies the same short-circuit selection before a global aggregate.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FilteredAggregate()
    {
        var database = await CreateAsync();
        const string sql = "SELECT COUNT(*) AS n FROM t WHERE id <> 0 AND a + 1 > 0";
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(database, sql, SqlVectorizedFixture.FilteredAggregate);
        await Assert.That(result).IsEqualTo("n=Int64:2;\n");
    }

    /// <summary>Stops an unordered scan at LIMIT before evaluating a later overflow lane.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task LimitStopsBeforeOverflow()
    {
        var database = await CreateAsync();
        const string safe = "SELECT id FROM t WHERE a + 1 > 0 LIMIT 1";
        const string failing = "SELECT id FROM t WHERE a + 1 > 0 LIMIT 2";
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(database, safe, FilteredProjection);
        await Assert.That(result).IsEqualTo("id=Int32:1;\n");
        var error = await SqlVectorizedFixture.AssertEquivalentAsync(database, failing, FilteredProjection);
        await Assert.That(error).IsEqualTo(Overflow);
    }

    /// <summary>Re-enumerates one short-circuiting query without stale selection state.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Replay()
    {
        var database = await CreateAsync();
        const string sql = "SELECT id FROM t WHERE id <> 0 AND a + 1 > 0";
        var query = database.Current.QuerySql(sql, CancellationToken.None);
        var first = await query.ToArrayAsync();
        var second = await query.ToArrayAsync();
        const int count = 2;
        await Assert.That(first.Length).IsEqualTo(count);
        await Assert.That(second.Length).IsEqualTo(count);
        await Assert.That(first[0][IdColumn]).IsEqualTo(1);
        await Assert.That(second[0][IdColumn]).IsEqualTo(1);
        await Assert.That(first[1][IdColumn]).IsEqualTo(count);
        await Assert.That(second[1][IdColumn]).IsEqualTo(count);
    }

    /// <summary>Creates one overflow row after the first safe row.</summary>
    /// <returns>Populated database.</returns>
    private static async Task<Database> CreateAsync()
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE t (id INTEGER, a INTEGER, gate BOOLEAN)", CancellationToken.None);
        _ = await database.ExecuteSqlAsync("INSERT INTO t VALUES (1, 2, NULL), (0, 2147483647, NULL), (2, 4, true)", CancellationToken.None);
        return database;
    }
}
