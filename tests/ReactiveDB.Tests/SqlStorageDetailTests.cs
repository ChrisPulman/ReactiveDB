// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks optional segment details in storage metadata table queries.</summary>
public sealed class SqlStorageDetailTests
{
    /// <summary>Column Count.</summary>
    private const int ColumnCount = 2;

    /// <summary>Detail Field.</summary>
    private const string DetailField = "segment_info";

    /// <summary>The optional flag controls the final field and its value for each column.</summary>
    /// <param name="arguments">Table function arguments.</param>
    /// <param name="includeDetails">Whether segment details are expected.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("'t', true", true)]
    [Arguments("'t', false", false)]
    [Arguments("'t', include_segment_info := true", true)]
    [Arguments("'t'", false)]
    public async Task SegmentInfoIsOptional(string arguments, bool includeDetails)
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (id INTEGER, label VARCHAR)", default);
        var rows = await db.Current.QuerySql($"SELECT * FROM pragma_storage_info({arguments})", default).ToArrayAsync();
        var baseline = await db.Current.QuerySql("SELECT * FROM pragma_storage_info('t', false)", default).ToArrayAsync();

        await Assert.That(rows.Length).IsEqualTo(ColumnCount);
        await Assert.That(baseline.Length).IsEqualTo(rows.Length);
        foreach (var row in rows)
        {
            await Assert.That(row.ContainsKey(DetailField)).IsEqualTo(includeDetails);
            await Assert.That(row.Count).IsEqualTo(baseline[0].Count + (includeDetails ? 1 : 0));
            if (!includeDetails)
            {
                continue;
            }

            string? last = null;
            foreach (var key in row.Keys)
            {
                last = key;
            }

            await Assert.That(last).IsEqualTo(DetailField);
            await Assert.That(row[DetailField]).IsEqualTo("row-store; validity=inline");
        }
    }

    /// <summary>Detailed metadata remains available through aliases, filtering and a CTE.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SegmentInfoCanBeFilteredThroughCteAndAlias()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (id INTEGER, label VARCHAR)", default);
        const string sql = "WITH details AS (SELECT s.column_name, s.segment_info FROM pragma_storage_info('t', true) AS s WHERE s.column_name = 'id') "
            + "SELECT d.column_name AS name, d.segment_info AS detail FROM details AS d WHERE d.segment_info = 'row-store; validity=inline'";
        var rows = await db.Current.QuerySql(sql, default).ToArrayAsync();

        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0]["name"]).IsEqualTo("id");
        await Assert.That(rows[0]["detail"]).IsEqualTo("row-store; validity=inline");
    }
}
