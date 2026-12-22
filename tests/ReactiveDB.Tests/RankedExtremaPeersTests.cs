// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections;
using System.Globalization;

namespace ReactiveDB.Tests;

/// <summary>Checks ranked extrema over peer-aware window frames.</summary>
public sealed class RankedExtremaPeersTests
{
    /// <summary>Input with two peer groups, duplicate values, and a null.</summary>
    private const string Source = " FROM (VALUES (1,1,30),(2,1,10),(3,2,20),(4,4,10),(5,4,NULL)) t(id,k,v) ORDER BY id";

    /// <summary>Ascending pair containing the smallest and largest values.</summary>
    private const string LowHigh = "10,30";

    /// <summary>Ascending pair containing the smallest and middle values.</summary>
    private const string LowMiddle = "10,20";

    /// <summary>Repeated smallest value.</summary>
    private const string LowLow = "10,10";

    /// <summary>Descending pair containing the largest and smallest values.</summary>
    private const string HighLow = "30,10";

    /// <summary>Descending pair containing the largest and middle values.</summary>
    private const string HighMiddle = "30,20";

    /// <summary>Descending pair containing the middle and smallest values.</summary>
    private const string MiddleLow = "20,10";

    /// <summary>Single smallest value.</summary>
    private const string Low = "10";

    /// <summary>GROUPS includes the previous peer group even when key values are distant.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Groups_IncludesPreviousPeerGroup()
    {
        const string frame = "ORDER BY k GROUPS BETWEEN 1 PRECEDING AND CURRENT ROW";
        await CheckAsync(frame, [LowHigh, LowHigh, LowMiddle, LowMiddle, LowMiddle], [HighLow, HighLow, HighMiddle, MiddleLow, MiddleLow]);
    }

    /// <summary>RANGE excludes keys outside the numeric offset and preserves short results.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Range_ExcludesDistantKeys()
    {
        const string frame = "ORDER BY k RANGE BETWEEN 1 PRECEDING AND CURRENT ROW";
        await CheckAsync(frame, [LowHigh, LowHigh, LowMiddle, Low, Low], [HighLow, HighLow, HighMiddle, Low, Low]);
    }

    /// <summary>EXCLUDE GROUP removes all peers before selecting ordered extrema.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ExcludeGroup_RemovesPeers()
    {
        const string frame = "ORDER BY k GROUPS BETWEEN UNBOUNDED PRECEDING AND UNBOUNDED FOLLOWING EXCLUDE GROUP";
        await CheckAsync(frame, [LowMiddle, LowMiddle, LowLow, LowMiddle, LowMiddle], [MiddleLow, MiddleLow, HighLow, HighMiddle, HighMiddle]);
    }

    /// <summary>EXCLUDE TIES keeps the current row while excluding its other peers.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ExcludeTies_KeepsCurrentRow()
    {
        const string frame = "ORDER BY k RANGE BETWEEN UNBOUNDED PRECEDING AND UNBOUNDED FOLLOWING EXCLUDE TIES";
        await CheckAsync(frame, [LowMiddle, LowLow, LowLow, LowLow, LowMiddle], [HighMiddle, MiddleLow, HighMiddle, HighMiddle, HighMiddle]);
    }

    /// <summary>Checks list lengths, ordering, and values for every output row.</summary>
    /// <param name="frame">Window definition.</param>
    /// <param name="minimum">Expected minimum lists.</param>
    /// <param name="maximum">Expected maximum lists.</param>
    /// <returns>Test completion.</returns>
    private static async Task CheckAsync(string frame, string[] minimum, string[] maximum)
    {
        var sql = $"SELECT min(v,2) OVER ({frame}) AS lo, max(v,2) OVER ({frame}) AS hi" + Source;
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(minimum.Length);
        await Assert.That(rows.Length).IsEqualTo(maximum.Length);
        for (var index = 0; index < rows.Length; index++)
        {
            await CheckListAsync((IList)rows[index]["lo"]!, minimum[index]);
            await CheckListAsync((IList)rows[index]["hi"]!, maximum[index]);
        }
    }

    /// <summary>Checks each value in a ranked list in order.</summary>
    /// <param name="actual">Actual ranked list.</param>
    /// <param name="expected">Comma-separated expected values.</param>
    /// <returns>Test completion.</returns>
    private static async Task CheckListAsync(IList actual, string expected)
    {
        var parts = expected.Split(',');
        await Assert.That(actual.Count).IsEqualTo(parts.Length);
        for (var index = 0; index < parts.Length; index++)
        {
            await Assert.That(Convert.ToString(actual[index], CultureInfo.InvariantCulture)).IsEqualTo(parts[index]);
        }
    }
}
