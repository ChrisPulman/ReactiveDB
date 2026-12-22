// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks nullable integer expressions across vector mask and scan batch boundaries.</summary>
public sealed class SqlIntegerBatchNullTests
{
    /// <summary>Number of surviving rows.</summary>
    private const int FilteredCount = 1366;

    /// <summary>Two full batches and a partial tail.</summary>
    private const int RecordCount = 4099;

    /// <summary>Arithmetic combines the null masks of both operands, including nested expressions.</summary>
    /// <param name="filter">Whether to use a sparse filter before projection.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task NullableArithmeticMatchesRowEngineAcrossBatches(bool filter)
    {
        var database = await CreateAsync();
        var where = filter ? " WHERE id >= 2733" : string.Empty;
        var plan = filter ? "scan, filter, computed projection" : "scan, computed projection";
        string[] expressions = ["a + b", "a - b", "a * b", "(a + b) * c", "a - (b * c)"];

        foreach (var expression in expressions)
        {
            var sql = $"SELECT id, {expression} AS value FROM t{where}";
            var result = await SqlVectorizedFixture.AssertEquivalentAsync(database, sql, plan);
            await Assert.That((expression, result.StartsWith('!'))).IsEqualTo((expression, false));
            await Assert.That((expression, result.AsSpan().Count('\n'))).IsEqualTo((expression, filter ? FilteredCount : RecordCount));
            await Assert.That((expression, result.Contains("value=:;", StringComparison.Ordinal))).IsEqualTo((expression, true));
            await Assert.That((expression, result.Contains("value=Int64:", StringComparison.Ordinal))).IsEqualTo((expression, true));
        }
    }

    /// <summary>A null sibling cannot suppress overflow in a separately evaluated subtree.</summary>
    /// <param name="filter">Whether the row is selected by a filter.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task NullSiblingDoesNotHideNestedOverflow(bool filter)
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE t (id INTEGER, n BIGINT, a BIGINT, b BIGINT)", CancellationToken.None);
        _ = await database.ExecuteSqlAsync("INSERT INTO t VALUES (1, NULL, 9223372036854775807, 1)", CancellationToken.None);
        var where = filter ? " WHERE id = 1" : string.Empty;
        var plan = filter ? "scan, filter, computed projection" : "scan, computed projection";
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(database, $"SELECT n + (a + b) AS value FROM t{where}", plan);
        await Assert.That(result).IsEqualTo("!OverflowException");
    }

    /// <summary>Builds independent masks that change around 64-bit mask and 2048-row batch boundaries.</summary>
    /// <returns>The populated database.</returns>
    private static async Task<Database> CreateAsync()
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE t (id INTEGER, a BIGINT, b BIGINT, c BIGINT)", CancellationToken.None);
        _ = await database.ExecuteSqlAsync(
            "INSERT INTO t SELECT i, CASE WHEN i % 7 = 0 THEN NULL ELSE i % 41 - 20 END, "
            + "CASE WHEN i % 11 = 0 THEN NULL ELSE i % 17 - 8 END, "
            + "CASE WHEN i % 13 = 0 THEN NULL ELSE i % 5 - 2 END FROM range(4099) r(i)", CancellationToken.None);
        return database;
    }
}
