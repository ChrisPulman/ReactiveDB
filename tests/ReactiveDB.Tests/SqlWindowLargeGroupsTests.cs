// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks large peer group displacements.</summary>
public sealed class SqlWindowLargeGroupsTests
{
    /// <summary>Offsets beyond a physical partition size still clip at partition edges.</summary>
    /// <param name="offset">Constant displacement.</param>
    /// <returns>The test operation.</returns>
    [Test]
    [Arguments("2147483648")]
    [Arguments("9223372036854775807")]
    public async Task LargeGroupsOffsetsClip(string offset)
    {
        const int rowCount = 3;
        var sql = $"SELECT COUNT(*) OVER (ORDER BY k GROUPS BETWEEN {offset} PRECEDING AND {offset} FOLLOWING) AS n FROM (VALUES (1), (1), (2)) t(k)";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(rowCount);
        foreach (var row in rows)
        {
            await Assert.That(row["n"]).IsEqualTo((long)rowCount);
        }
    }

    /// <summary>Preserves the existing offset bound for other frame types.</summary>
    /// <returns>The test operation.</returns>
    [Test]
    public async Task RangeOversizedOffsetIsRejected() =>
        await Assert.That(static async () => await new Database().Current.QuerySql(
            "SELECT COUNT(*) OVER (ORDER BY i RANGE 2147483648 PRECEDING) FROM range(1) t(i)",
            CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
}
