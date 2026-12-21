// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks filtered grouped reductions over nullable keys.</summary>
public sealed class SqlVectorizedFilterGroupTests
{
    /// <summary>Groups retain first-seen order even when their aggregate filters match no rows.</summary>
    /// <param name="outerFilter">Whether a WHERE clause filters input before grouping.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task FilteredReductionsPreserveGroups(bool outerFilter)
    {
        const int groupCount = 4;
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE telemetry (id INTEGER, k INTEGER, v INTEGER)", CancellationToken.None);
        _ = await database.ExecuteSqlAsync(
            "INSERT INTO telemetry VALUES (1,2,10),(2,NULL,20),(3,1,-4),(4,2,-5),"
            + "(5,NULL,NULL),(6,1,-1),(7,3,NULL)",
            CancellationToken.None);
        var sql = "SELECT k, COUNT(*) AS n, COUNT(k) FILTER (WHERE v > 0) AS key_count, "
            + "COUNT(v) FILTER (WHERE v > 0) AS value_count, MIN(k) FILTER (WHERE v > 0) AS low_key, "
            + "SUM(k) FILTER (WHERE v > 0) AS key_sum FROM telemetry"
            + (outerFilter ? " WHERE id > 1" : string.Empty)
            + " GROUP BY k";
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(
            database,
            sql,
            outerFilter ? SqlVectorizedFixture.FilteredLocalGrouped : SqlVectorizedFixture.LocalGrouped);
        var rows = result.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        await Assert.That(rows.Length).IsEqualTo(groupCount);
        if (outerFilter)
        {
            await Assert.That(rows[0]).StartsWith("k=:;n=Int64:2;key_count=Int64:0;value_count=Int64:1;");
            await Assert.That(rows[1]).StartsWith("k=Int32:1;n=Int64:2;key_count=Int64:0;value_count=Int64:0;");
            await Assert.That(rows[2]).StartsWith("k=Int32:2;n=Int64:1;key_count=Int64:0;value_count=Int64:0;");
        }
        else
        {
            await Assert.That(rows[0]).StartsWith("k=Int32:2;n=Int64:2;key_count=Int64:1;value_count=Int64:1;");
            await Assert.That(rows[1]).StartsWith("k=:;n=Int64:2;key_count=Int64:0;value_count=Int64:1;");
            await Assert.That(rows[2]).StartsWith("k=Int32:1;n=Int64:2;key_count=Int64:0;value_count=Int64:0;");
        }

        await Assert.That(rows[3]).StartsWith("k=Int32:3;n=Int64:1;key_count=Int64:0;value_count=Int64:0;");
    }
}
