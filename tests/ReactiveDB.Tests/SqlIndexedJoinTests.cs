// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks SQL equality joins across indexed and mixed numeric keys.</summary>
public sealed class SqlIndexedJoinTests
{
    /// <summary>Expected right row 1 identifier.</summary>
    private const int RightId1 = 11;

    /// <summary>Expected right row 3 identifier.</summary>
    private const int RightId3 = 13;

    /// <summary>Expected left row 2 identifier.</summary>
    private const int LeftId2 = 2;

    /// <summary>Expected left row 3 identifier.</summary>
    private const int LeftId3 = 3;

    /// <summary>Expected left row 4 identifier.</summary>
    private const int LeftId4 = 4;

    /// <summary>Expected right row 4 identifier.</summary>
    private const int RightId4 = 14;

    /// <summary>Expected right row 7 identifier.</summary>
    private const int RightId7 = 17;

    /// <summary>Expected right row 2 identifier.</summary>
    private const int RightId2 = 12;

    /// <summary>Expected right row 6 identifier.</summary>
    private const int RightId6 = 16;

    /// <summary>Expected right row 5 identifier.</summary>
    private const int RightId5 = 15;

    /// <summary>Expected third row 1 identifier.</summary>
    private const int ThirdId1 = 21;

    /// <summary>Expected third row 2 identifier.</summary>
    private const int ThirdId2 = 22;

    /// <summary>Expected third row 3 identifier.</summary>
    private const int ThirdId3 = 23;

    /// <summary>Checks duplicate probe and build keys, null exclusion, and outer row order.</summary>
    /// <param name="type">The integer key type.</param>
    /// <param name="kind">The join direction.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("INTEGER", "INNER")]
    [Arguments("BIGINT", "INNER")]
    [Arguments("INTEGER", "LEFT")]
    [Arguments("BIGINT", "LEFT")]
    [Arguments("INTEGER", "RIGHT")]
    [Arguments("BIGINT", "RIGHT")]
    [Arguments("INTEGER", "FULL")]
    [Arguments("BIGINT", "FULL")]
    public async Task EqualityPreservesDuplicatesAndOuterOrder(string type, string kind)
    {
        var sql = "SELECT l.id AS left_id, r.id AS right_id "
            + $"FROM (SELECT id, CAST(k AS {type}) AS k FROM (VALUES (1, 2), (2, 2), (3, 9), (4, NULL)) s(id, k)) l "
            + $"{kind} JOIN (SELECT id, CAST(k AS {type}) AS k FROM "
            + "(VALUES (11, 2), (12, 7), (13, 2), (14, NULL), (15, 8), (16, 7), (17, NULL)) s(id, k)) r ON l.k = r.k";
        object?[][] matches = [[1, RightId1], [1, RightId3], [LeftId2, RightId1], [LeftId2, RightId3]];
        object?[][] leftOnly = [[LeftId3, null], [LeftId4, null]];
        object?[][] rightOnly = [[null, RightId4], [null, RightId7], [null, RightId2], [null, RightId6], [null, RightId5]];
        var expected = kind switch
        {
            "LEFT" => [.. matches, .. leftOnly],
            "RIGHT" => [.. matches, .. rightOnly],
            "FULL" => [.. matches, .. leftOnly, .. rightOnly],
            _ => matches,
        };

        await GroupingAssertions.CheckAsync(sql, expected);
    }

    /// <summary>Retains qualified keys and duplicate expansion through a subsequent join.</summary>
    /// <param name="type">The integer key type.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("INTEGER")]
    [Arguments("BIGINT")]
    public async Task EqualityJoinChainRetainsPriorKeys(string type)
    {
        var sql = "SELECT a.id AS a_id, b.id AS b_id, c.id AS c_id "
            + $"FROM (SELECT id, CAST(k AS {type}) AS k FROM (VALUES (1, 2), (2, 3), (3, NULL)) s(id, k)) a "
            + $"LEFT JOIN (SELECT id, CAST(k AS {type}) AS k FROM (VALUES (11, 2), (12, 2), (13, 3)) s(id, k)) b ON a.k = b.k "
            + $"LEFT JOIN (SELECT id, CAST(k AS {type}) AS k FROM (VALUES (21, 2), (22, 2), (23, 3)) s(id, k)) c ON b.k = c.k";

        await GroupingAssertions.CheckAsync(
            sql,
            [[1, RightId1, ThirdId1], [1, RightId1, ThirdId2], [1, RightId2, ThirdId1], [1, RightId2, ThirdId2], [LeftId2, RightId3, ThirdId3], [LeftId3, null, null]]);
    }

    /// <summary>Matches numerically equal decimal and integer keys without truncating fractions.</summary>
    /// <param name="type">The integer key type.</param>
    /// <param name="decimalOnLeft">Whether decimal keys are on the probe side.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("INTEGER", false)]
    [Arguments("BIGINT", false)]
    [Arguments("INTEGER", true)]
    [Arguments("BIGINT", true)]
    public async Task MixedDecimalEqualityPreservesNumericSemantics(string type, bool decimalOnLeft)
    {
        var integers = $"(SELECT id, CAST(k AS {type}) AS k FROM (VALUES (1, 2), (2, 2), (3, 3), (4, NULL)) s(id, k))";
        const string decimals = "(SELECT id, CAST(k AS DECIMAL(10, 2)) AS k FROM (VALUES (11, 2.00), (12, 2.50), (13, 2.00), (14, NULL)) s(id, k))";
        var sql = $"SELECT l.id AS left_id, r.id AS right_id FROM {(decimalOnLeft ? decimals : integers)} l INNER JOIN {(decimalOnLeft ? integers : decimals)} r ON l.k = r.k";
        object?[][] expected = decimalOnLeft
            ? [[RightId1, 1], [RightId1, LeftId2], [RightId3, 1], [RightId3, LeftId2]]
            : [[1, RightId1], [1, RightId3], [LeftId2, RightId1], [LeftId2, RightId3]];

        await GroupingAssertions.CheckAsync(sql, expected);
    }
}
