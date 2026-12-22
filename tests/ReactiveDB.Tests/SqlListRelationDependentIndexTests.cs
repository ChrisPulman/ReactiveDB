// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies list positions in dependent relations.</summary>
public sealed class SqlListRelationDependentIndexTests
{
    /// <summary>Indexes each outer list with its own generated positions.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public Task QualifiedCorrelatedPositions()
    {
        const int secondId = 2;
        const int firstValue = 10;
        const int secondValue = 20;
        const int thirdValue = 30;
        const long secondPosition = 2L;
        const long thirdPosition = 3L;
        const int secondLookup = 2;
        const string sql = "SELECT t.id, g.i, t.items[g.i], list_position(t.items, t.items[g.i]) "
            + "FROM (VALUES (1, [10, 20, 10]), (2, [30]), (3, [])) t(id, items) "
            + "CROSS JOIN generate_subscripts(t.items, 1) g(i) ORDER BY t.id, g.i";

        return GroupingAssertions.CheckAsync(
            sql,
        [
            [1, 1L, firstValue, 1],
            [1, secondPosition, secondValue, secondLookup],
            [1, thirdPosition, firstValue, 1],
            [secondId, 1L, thirdValue, 1],
        ]);
    }
}
