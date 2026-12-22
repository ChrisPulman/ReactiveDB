// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks secondary computed keys while a bounded heap repeatedly replaces its root.</summary>
public sealed class SqlSecondaryHeapTests
{
    /// <summary>Input spans more than two vector batches.</summary>
    private const int RowCount = (SqlVectorizedScan.Capacity * 3) + 17;

    /// <summary>Small heap pages split groups of fully equal sort keys.</summary>
    private const int PageSize = 19;

    /// <summary>Rows skipped before returning the page.</summary>
    private const int PageOffset = 7;

    /// <summary>Computed secondary keys remain attached to their rows through replacements and rejections.</summary>
    /// <param name="direction">Direction of the first computed key.</param>
    /// <param name="filtered">Whether to exclude some candidate rows.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("ASC", false)]
    [Arguments("DESC", false)]
    [Arguments("ASC", true)]
    [Arguments("DESC", true)]
    public async Task SecondaryKeysSurviveRepeatedHeapUpdates(string direction, bool filtered)
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (id INTEGER, primary_key INTEGER, d DOUBLE, e DOUBLE, f DOUBLE, bucket INTEGER)", token);
        var insert = string.Create(
            System.Globalization.CultureInfo.InvariantCulture,
            $"INSERT INTO t SELECT i, 1, CASE WHEN i % 2 = 0 THEN ( {RowCount} - i ) * 0.25 ELSE i * 0.25 END, (i % 13) * 0.5, (i % 7) * 0.125, i % 5 FROM range({RowCount}) r(i)");
        _ = await db.ExecuteSqlAsync(insert, token);
        var filter = filtered ? " WHERE bucket <> 0" : string.Empty;
        var sql = string.Create(
            System.Globalization.CultureInfo.InvariantCulture,
            $"SELECT id, d + d AS x, e + e AS y, f + f AS z FROM t{filter} ORDER BY primary_key, d + d {direction}, e + e DESC, f + f ASC LIMIT {PageSize} OFFSET {PageOffset}");
        var plan = filtered ? "scan, filter, top n, computed projection" : "scan, top n, computed projection";
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(db, sql, plan);
        await Assert.That(result.StartsWith('!')).IsFalse();
        await Assert.That(result.AsSpan().Count('\n')).IsEqualTo(PageSize);

        // Removing the varying key leaves many complete peers. The page must retain input order.
        var peers = string.Create(
            System.Globalization.CultureInfo.InvariantCulture,
            $"SELECT id, e + e AS y, f + f AS z FROM t{filter} ORDER BY primary_key, e + e {direction}, f + f DESC LIMIT {PageSize} OFFSET {PageOffset}");
        var peerResult = await SqlVectorizedFixture.AssertEquivalentAsync(db, peers, plan);
        await Assert.That(peerResult.StartsWith('!')).IsFalse();
        await Assert.That(peerResult.AsSpan().Count('\n')).IsEqualTo(PageSize);
    }
}
