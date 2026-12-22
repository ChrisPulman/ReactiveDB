// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Tests named windows with row-dependent frame distances.</summary>
public sealed class WindowVariableNamedTests
{
    /// <summary>Expected sum of 10.</summary>
    private const decimal Sum10 = 10M;

    /// <summary>Expected row identifier of 2.</summary>
    private const int Id2 = 2;

    /// <summary>Expected sum of 30.</summary>
    private const decimal Sum30 = 30M;

    /// <summary>Expected count of 2.</summary>
    private const long Count2 = 2L;

    /// <summary>Expected row identifier of 3.</summary>
    private const int Id3 = 3;

    /// <summary>Expected sum of 60.</summary>
    private const decimal Sum60 = 60M;

    /// <summary>Expected count of 3.</summary>
    private const long Count3 = 3L;

    /// <summary>Expected row identifier of 4.</summary>
    private const int Id4 = 4;

    /// <summary>Expected sum of 40.</summary>
    private const decimal Sum40 = 40M;

    /// <summary>Expected row identifier of 5.</summary>
    private const int Id5 = 5;

    /// <summary>Expected sum of 50.</summary>
    private const decimal Sum50 = 50M;

    /// <summary>Expected sum of 90.</summary>
    private const decimal Sum90 = 90M;

    /// <summary>Shares a dynamic frame derived from a partitioned and ordered window between aggregates.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task DerivedNamedFrameUsesEachRowsDistance()
    {
        const string sql = """
            SELECT id, SUM(v) OVER moving AS total, COUNT(*) OVER moving AS frame_count
            FROM (VALUES (1, 'a', 10, 0), (2, 'a', 20, 1), (3, 'a', 30, 2),
                         (4, 'b', 40, 2), (5, 'b', 50, 0)) t(id, g, v, distance)
            WINDOW base_rows AS (PARTITION BY g ORDER BY id),
                   moving AS (base_rows ROWS BETWEEN distance PRECEDING AND CURRENT ROW)
            ORDER BY id
            """;
        object?[][] expected =
        [
            [1, Sum10, 1L],
            [Id2, Sum30, Count2],
            [Id3, Sum60, Count3],
            [Id4, Sum40, 1L],
            [Id5, Sum50, 1L],
        ];
        await GroupingAssertions.CheckAsync(sql, expected);
    }

    /// <summary>Filters results after evaluating a named dynamic frame.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task QualifyFiltersNamedDynamicFrameOutput()
    {
        const string sql = """
            SELECT id, SUM(v) OVER moving AS total, COUNT(*) OVER moving AS frame_count
            FROM (VALUES (1, 10, 0), (2, 20, 1), (3, 30, 0), (4, 40, 2)) t(id, v, distance)
            WINDOW base_rows AS (ORDER BY id),
                   moving AS (base_rows ROWS BETWEEN distance PRECEDING AND CURRENT ROW)
            QUALIFY frame_count > 1
            ORDER BY id
            """;
        object?[][] expected = [[Id2, Sum30, Count2], [Id4, Sum90, Count3]];
        await GroupingAssertions.CheckAsync(sql, expected);
    }

    /// <summary>Rejects copying a named window that already contains a dynamic frame.</summary>
    /// <param name="sql">Query that attempts to copy a framed window.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("SELECT SUM(v) OVER (moving) FROM (VALUES (1, 0)) t(v, distance) WINDOW moving AS (ORDER BY v ROWS BETWEEN distance PRECEDING AND CURRENT ROW)")]
    [Arguments("SELECT SUM(v) OVER copied FROM (VALUES (1, 0)) t(v, distance) WINDOW moving AS (ORDER BY v ROWS BETWEEN distance PRECEDING AND CURRENT ROW), copied AS (moving)")]
    public async Task CopyingDynamicFrameThrows(string sql) =>
        await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
}
