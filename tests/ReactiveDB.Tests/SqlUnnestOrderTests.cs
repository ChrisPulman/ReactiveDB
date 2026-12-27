// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using static ReactiveDB.Tests.SqlCatalogTestHelpers;

namespace ReactiveDB.Tests;

/// <summary>Expanded lists inside an expression can be ordered, limited and nested.</summary>
public sealed class SqlUnnestOrderTests
{
    /// <summary>One source row.</summary>
    private const string Setup = "CREATE TABLE t (a INTEGER, b INTEGER); INSERT INTO t VALUES (7, 8);";

    /// <summary>The expanded value is already a column when the outer plan sorts it.</summary>
    /// <param name="sql">Query.</param>
    /// <param name="expected">Expected values.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT UNNEST([1, 2]) + 1, a FROM t ORDER BY a", "2,3")]
    [Arguments("SELECT UNNEST([1, 2]) + 1 AS v, a FROM t ORDER BY v DESC", "3,2")]
    [Arguments("SELECT UNNEST([1, 2]) + 1, a FROM t ORDER BY a LIMIT 1", "2")]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task Sorts(string sql, string expected) => ReadsAsync(Setup, sql, expected);

    /// <summary>Sorting by a column that is not in the list is an error instead of endless recursion.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsHiddenSortKey()
    {
        var database = new Database();
        await SetupAsync(database, Setup);
        await Assert.That(async () => await ReadAsync(database.Current, "SELECT UNNEST([1, 2]) + 1, a FROM t ORDER BY b")).Throws<Exception>();
    }
}
