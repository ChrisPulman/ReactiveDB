// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks comparison policies and source values retained through chained outer joins.</summary>
public sealed class SqlChainedPolicyTests
{
    /// <summary>Left source whose comparison policy also applies to null-extended rows.</summary>
    private const string LeftSource = "(SELECT 'left' COLLATE nocase.noaccent AS k) a";

    /// <summary>Right source supplying an unmatched accented key.</summary>
    private const string RightSource = "(SELECT 'É' AS k) b";

    /// <summary>Retains coalesced right-only keys and their policies for another USING join.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task FullUsingFeedsUsing()
    {
        const string sql = $"SELECT k, a.k, b.k, c.k FROM {LeftSource} FULL JOIN {RightSource} USING (k) LEFT JOIN (SELECT 'e' AS k) c USING (k) ORDER BY k DESC";
        await GroupingAssertions.CheckAsync(sql, [["left", "left", null, null], ["É", null, "É", "e"]]);
    }

    /// <summary>Retains qualified prior values and the merged key policy for later ON joins.</summary>
    /// <param name="predicate">A later predicate using either a qualified or merged key.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("b.k = c.other")]
    [Arguments("k = c.other")]
    public async Task FullUsingFeedsOn(string predicate)
    {
        var sql = $"SELECT k, a.k, b.k, c.other FROM {LeftSource} FULL JOIN {RightSource} USING (k)"
            + $" LEFT JOIN (SELECT 'e' COLLATE nocase.noaccent AS other) c ON {predicate} ORDER BY k DESC";
        await GroupingAssertions.CheckAsync(sql, [["left", "left", null, null], ["É", null, "É", "e"]]);
    }

    /// <summary>Does not match null-extended qualified keys in a subsequent collated join.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task LaterOnKeepsNullExtendedValues()
    {
        const string sql = $"SELECT k, a.k, b.k, c.other FROM {LeftSource} FULL JOIN {RightSource} USING (k) LEFT JOIN (SELECT 'e' COLLATE nocase.noaccent AS other) c ON a.k=c.other ORDER BY k DESC";
        await GroupingAssertions.CheckAsync(sql, [["left", "left", null, null], ["É", null, "É", null]]);
    }
}
