// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Validates full regular expression predicate matching.</summary>
public sealed class SqlSimilarTests
{
    /// <summary>Checks matches, negation, literals and null propagation.</summary>
    /// <param name="predicate">SQL predicate.</param>
    /// <param name="expected">Expected matching row count.</param>
    /// <returns>Test task.</returns>
    [Test]
    [Arguments("'abc' SIMILAR TO 'abc'", 1)]
    [Arguments("'abc' SIMILAR TO 'a'", 0)]
    [Arguments("'abc' SIMILAR TO '.*(b|d).*'", 1)]
    [Arguments("'abc' NOT SIMILAR TO 'abc'", 0)]
    [Arguments("'abc' NOT SIMILAR TO 'a'", 1)]
    [Arguments("NULL SIMILAR TO 'a'", 0)]
    [Arguments("'abc' SIMILAR TO NULL", 0)]
    [Arguments("'abc' SIMILAR TO 'a%'", 0)]
    [Arguments("'' SIMILAR TO ''", 1)]
    public async Task Matches(string predicate, int expected)
    {
        var count = 0;
        await foreach (var row in new Database().Current.QuerySql($"SELECT 1 WHERE {predicate}", CancellationToken.None))
        {
            count++;
        }

        await Assert.That(count).IsEqualTo(expected);
    }
}
