// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks computed distinct keys and ordering across execution paths.</summary>
public sealed class SqlOrderedDistinctComputedTests
{
    /// <summary>Plan for an unbounded ordered distinct query with computed output.</summary>
    private const string SortPlan = "scan, distinct, sort, computed projection";

    /// <summary>Plan for a bounded ordered distinct query with computed output.</summary>
    private const string TopPlan = "scan, distinct, top n, computed projection";

    /// <summary>Computed wide integer distinct keys retain their order and duplicates collapse before paging.</summary>
    /// <param name="page">Optional page clause.</param>
    /// <param name="plan">Expected execution plan.</param>
    /// <param name="expected">Expected ordered values.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("", SortPlan, "value=Int64:9007199254740997;\nvalue=Int64:9007199254740996;\nvalue=Int64:9007199254740995;\nvalue=Int64:9007199254740994;\nvalue=Int64:9007199254740993;\n")]
    [Arguments(" LIMIT 2 OFFSET 1", TopPlan, "value=Int64:9007199254740996;\nvalue=Int64:9007199254740995;\n")]
    public async Task ComputedIntegerDistinctKeysAreOrdered(string page, string plan, string expected)
    {
        var database = await CreateDatabaseAsync();
        var sql = $"SELECT DISTINCT k + 1 AS value FROM items ORDER BY k + 1 DESC{page}";
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(database, sql, plan);
        await Assert.That(result).IsEqualTo(expected);
    }

    /// <summary>Computed integer keys choose winners using computed decimal and integer order terms.</summary>
    /// <param name="page">Optional page clause.</param>
    /// <param name="plan">Expected execution plan.</param>
    /// <param name="expected">Expected ordered winner values.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("", SortPlan, "value=Int32:31;\nvalue=Int32:11;\nvalue=Int32:51;\n")]
    [Arguments(" LIMIT 2 OFFSET 1", TopPlan, "value=Int32:11;\nvalue=Int32:51;\n")]
    public async Task ComputedIntegerKeysSelectOrderedWinners(string page, string plan, string expected)
    {
        var database = await CreateDatabaseAsync();
        var sql = $"SELECT DISTINCT ON (k % 3) v + 1 AS value FROM items ORDER BY d + 0.01 DESC, k + 1 ASC{page}";
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(database, sql, plan);
        await Assert.That(result).IsEqualTo(expected);
    }

    /// <summary>Computed wide decimal keys choose the best computed integer secondary order term.</summary>
    /// <param name="page">Optional page clause.</param>
    /// <param name="plan">Expected execution plan.</param>
    /// <param name="expected">Expected ordered winner values.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("", SortPlan, "value=Int32:31;\nvalue=Int32:21;\nvalue=Int32:41;\n")]
    [Arguments(" LIMIT 1 OFFSET 1", TopPlan, "value=Int32:21;\n")]
    public async Task ComputedDecimalKeysSelectOrderedWinners(string page, string plan, string expected)
    {
        var database = await CreateDatabaseAsync();
        var sql = $"SELECT DISTINCT ON (d + 0.01) v + 1 AS value FROM items ORDER BY d + 0.01 DESC, k + 1 DESC{page}";
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(database, sql, plan);
        await Assert.That(result).IsEqualTo(expected);
    }

    /// <summary>Stored fixed-point expressions retain exact row evaluation.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task StoredDecimalOrderRetainsExactWinners()
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE prices (k INTEGER, d DECIMAL(28, 2))", CancellationToken.None);
        _ = await database.ExecuteSqlAsync("INSERT INTO prices VALUES (1,9007199254740993.25),(2,9007199254740993.26),(1,9007199254740993.27)", CancellationToken.None);
        const string sql = "SELECT DISTINCT ON (k) k FROM prices ORDER BY d + 1 DESC";
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(database, sql, SqlVectorizedFixture.None);
        await Assert.That(result).IsEqualTo("k=Int32:1;\nk=Int32:2;\n");
    }

    /// <summary>Creates duplicate and competing keys beyond exact double integer precision.</summary>
    /// <returns>The populated database.</returns>
    private static async Task<Database> CreateDatabaseAsync()
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE items (k BIGINT, d BIGINT, v INTEGER)", CancellationToken.None);
        _ = await database.ExecuteSqlAsync(
            "INSERT INTO items VALUES "
            + "(9007199254740992,9007199254740993,10),"
            + "(9007199254740992,9007199254740993,10),"
            + "(9007199254740995,9007199254740993,20),"
            + "(9007199254740993,9007199254740994,30),"
            + "(9007199254740996,9007199254740992,40),"
            + "(9007199254740994,9007199254740993,50)",
            CancellationToken.None);
        return database;
    }
}
