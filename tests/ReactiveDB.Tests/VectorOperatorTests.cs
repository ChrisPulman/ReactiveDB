// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks vector infix operators.</summary>
public sealed class VectorOperatorTests
{
    /// <summary>Checks projection, null propagation and predicate interaction.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Operators()
    {
        const double five = 5;
        await GroupingAssertions.CheckAsync("SELECT [0,0] <-> [3,4], [1,0] <=> [0,1], NULL <-> [1], [1] <=> NULL", [[five, 1D, null, null]]);
        await GroupingAssertions.CheckAsync("SELECT 1 WHERE [0,0] <-> [3,4] = 5 AND [1,0] <=> [1,0] = 0", [[1]]);
        await GroupingAssertions.CheckAsync("SELECT ([0,0] <-> [3,4]) + 1, CASE WHEN [1] <-> [1] = 0 THEN 1 ELSE 0 END", [[five + 1, 1]]);
    }

    /// <summary>Rejects invalid dimensions and operands through operators.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Invalid()
    {
        foreach (var sql in new[] { "SELECT [1] <-> []", "SELECT [NULL] <=> [1]", "SELECT 1 <-> [1]" })
        {
            await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync()).Throws<FormatException>();
        }
    }
}
