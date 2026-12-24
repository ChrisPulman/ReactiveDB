// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks distinct integer keys that share a physical input column.</summary>
public sealed class SqlIntegerLaneAliasTests
{
    /// <summary>Checks distinct projections of one column under separate aliases.</summary>
    /// <param name="column">Physical input column.</param>
    /// <param name="type">Expected CLR type of non-null values.</param>
    /// <returns>The test completion task.</returns>
    [Test]
    [Arguments("a", "Int32")]
    [Arguments("b", "Int64")]
    public async Task DistinctProjectsOneColumnUnderTwoAliases(string column, string type)
    {
        var db = await CreateAsync();
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(
            db,
            $"SELECT DISTINCT {column} AS first_value, {column} AS second_value FROM t",
            "scan, distinct, projection");
        string[] expected =
        [
            "first_value=:;second_value=:;",
            $"first_value={type}:1;second_value={type}:1;",
            $"first_value={type}:-1;second_value={type}:-1;",
        ];
        await Assert.That(result.Split('\n', StringSplitOptions.RemoveEmptyEntries)).IsEquivalentTo(expected);
    }

    /// <summary>Checks repeated key names in an unordered distinct-on query.</summary>
    /// <param name="column">Physical input column.</param>
    /// <param name="type">Expected CLR type of non-null values.</param>
    /// <returns>The test completion task.</returns>
    [Test]
    [Arguments("a", "Int32")]
    [Arguments("b", "Int64")]
    public async Task DistinctOnRepeatsPhysicalKey(string column, string type)
    {
        var db = await CreateAsync();
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(
            db,
            $"SELECT DISTINCT ON ({column}, {column}) {column} AS first_value, {column} AS second_value FROM t",
            "scan, distinct, projection");
        string[] expected =
        [
            "first_value=:;second_value=:;",
            $"first_value={type}:1;second_value={type}:1;",
            $"first_value={type}:-1;second_value={type}:-1;",
        ];
        await Assert.That(result.Split('\n', StringSplitOptions.RemoveEmptyEntries)).IsEquivalentTo(expected);
    }

    /// <summary>Creates integer inputs with null and repeated keys.</summary>
    /// <returns>The populated database.</returns>
    private static async Task<Database> CreateAsync()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (a INTEGER, b BIGINT)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("INSERT INTO t VALUES (NULL, NULL), (1, 1), (1, 1), (-1, -1), (NULL, NULL), (-1, -1)", CancellationToken.None);
        return db;
    }
}
