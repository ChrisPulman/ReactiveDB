// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks row numbering with a function-local ordering.</summary>
public sealed class OrderedRankRowTests
{
    /// <summary>Numbers rows within each preceding frame, preserving ties and final output order.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task RowNumber_OrderedFrame_UsesStableTiesAndRetainsNumbersAfterReordering()
    {
        const int firstId = 1;
        const int secondId = 2;
        const int thirdId = 3;
        const int fourthId = 4;
        const int fifthId = 5;
        const long firstPosition = 1;
        const long thirdPosition = 3;
        const long fourthPosition = 4;
        const string sql = "SELECT id, ROW_NUMBER(ORDER BY v) OVER (ORDER BY id ROWS UNBOUNDED PRECEDING) AS position"
            + " FROM (VALUES (3, 20), (1, 20), (5, 5), (4, 20), (2, 10)) t(id, v) ORDER BY id DESC";

        await GroupingAssertions.CheckAsync(
            sql,
            [
                [fifthId, firstPosition],
                [fourthId, fourthPosition],
                [thirdId, thirdPosition],
                [secondId, firstPosition],
                [firstId, firstPosition],
            ]);
    }
}
