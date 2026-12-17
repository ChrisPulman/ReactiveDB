// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks list end operations.</summary>
public sealed class ArrayEndsTests
{
    /// <summary>Expected value two.</summary>
    private const int Two = 2;

    /// <summary>Expected value three.</summary>
    private const int Three = 3;

    /// <summary>Checks ordering and empty and null lists.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EndOperations()
    {
        await GroupingAssertions.CheckAsync(
            "SELECT array_pop_back([1, 2, 3])[2], array_pop_front([1, 2, 3])[1], array_push_back([1, 2], 3)[3], array_push_front([1, 2], 3)[1]",
            [[Two, Two, Three, Three]]);
        await GroupingAssertions.CheckAsync(
            "SELECT array_length(array_pop_back([])), array_length(array_pop_front([])), array_length(array_pop_back([1])), array_length(array_pop_front([1]))",
            [[0, 0, 0, 0]]);
        await GroupingAssertions.CheckAsync(
            "SELECT array_length(array_push_back([1], NULL)), array_length(array_push_front([1], NULL)), "
            + "array_push_front([1, 2], 3)[3], array_pop_back([1, NULL, 3])[2]",
            [[Two, Two, Two, null]]);
        await GroupingAssertions.CheckAsync(
            "SELECT array_pop_back(NULL), array_pop_front(NULL), array_push_back(NULL, 1)[1], array_push_front(NULL, 2)[1], "
            + "array_push_back([1], NULL)[2], array_push_front([1], NULL)[1]",
            [[null, null, 1, Two, null, null]]);
    }

    /// <summary>Rejects invalid arities and non-list inputs.</summary>
    /// <param name="sql">Invalid SQL.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT array_pop_back()")]
    [Arguments("SELECT array_pop_front(1, 2)")]
    [Arguments("SELECT array_push_back([1])")]
    [Arguments("SELECT array_push_front([1], 2, 3)")]
    [Arguments("SELECT array_pop_back(1)")]
    [Arguments("SELECT array_pop_front(1)")]
    [Arguments("SELECT array_push_back(1, 2)")]
    [Arguments("SELECT array_push_front(1, 2)")]
    public async Task Invalid(string sql) =>
        await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
}
