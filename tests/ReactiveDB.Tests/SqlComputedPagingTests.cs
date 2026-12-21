// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks paging of computed numeric projections across scan batches.</summary>
public sealed class SqlComputedPagingTests
{
    /// <summary>Input spanning two complete batches and a partial third batch.</summary>
    private const int RecordCount = 5000;

    /// <summary>Filtered and unfiltered pages retain computed values, nulls and ordering at batch boundaries.</summary>
    /// <param name="sql">The computed projection and page to execute.</param>
    /// <param name="operators">Expected lowering description.</param>
    /// <param name="count">Expected number of rows in the page.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("SELECT d + a AS x, a FROM t LIMIT 7 OFFSET 2047", "scan, computed projection", 7)]
    [Arguments("SELECT d * 2 AS x, d - 1 AS y FROM t LIMIT 4 OFFSET 4095", "scan, computed projection", 4)]
    [Arguments("SELECT d + a AS x, g FROM t WHERE g = 1 LIMIT 7 OFFSET 682", "scan, filter, computed projection", 7)]
    [Arguments("SELECT d / 2 AS x, d + a AS y FROM t WHERE g = 1 LIMIT 10 OFFSET 1365", "scan, filter, computed projection", 10)]
    [Arguments("SELECT d + 1 AS x FROM t WHERE d IS NULL LIMIT 8 OFFSET 291", "scan, filter, computed projection", 8)]
    [Arguments("SELECT d + 1 AS x FROM t WHERE g = 1 LIMIT 0", "scan, filter, computed projection", 0)]
    [Arguments("SELECT d + 1 AS x FROM t WHERE g = 1 LIMIT 5 OFFSET 5000", "scan, filter, computed projection", 0)]
    [Arguments("SELECT d + 1 AS x FROM t WHERE a > 999 LIMIT 5", "scan, filter, computed projection", 0)]
    public async Task PageMatchesRowEngine(string sql, string operators, int count)
    {
        var db = await SqlVectorizedFixture.CreateAsync(RecordCount);
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(db, sql, operators);
        await Assert.That((sql, result.StartsWith('!'))).IsEqualTo((sql, false));
        await Assert.That((sql, result.AsSpan().Count('\n'))).IsEqualTo((sql, count));
    }

    /// <summary>Empty input produces an empty computed page in every execution mode.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task EmptyInputProducesEmptyPage()
    {
        var db = await SqlVectorizedFixture.CreateAsync(0);
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(db, "SELECT d + 1 AS x FROM t WHERE g = 1 LIMIT 4 OFFSET 2", "scan, filter, computed projection");
        await Assert.That(result).IsEqualTo(string.Empty);
    }
}
