// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks text selection before full and bounded mixed-key sorting.</summary>
public sealed class VectorTextOrderTests
{
    /// <summary>Two full batches and a partial tail with repeated sort peers.</summary>
    private const int RecordCount = 4099;

    /// <summary>Full sorting after text filtering.</summary>
    private const string SortPlan = "scan, filter, sort, projection";

    /// <summary>Bounded sorting after text filtering.</summary>
    private const string TopPlan = "scan, filter, top n, projection";

    /// <summary>Preserves null placement and peer order after mixed text predicates.</summary>
    /// <param name="predicate">Supported mixed text predicate.</param>
    /// <param name="bounded">Whether to request a bounded page.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("starts_with(s,'a') OR ends_with(s,'z')", false)]
    [Arguments("starts_with(s,'a') OR ends_with(s,'z')", true)]
    [Arguments("contains(s,needle) AND length(s) >= 2", false)]
    [Arguments("contains(s,needle) AND length(s) >= 2", true)]
    [Arguments("instr(s,'z') BETWEEN 1 AND 3 OR bit_length(s) = 8", false)]
    [Arguments("instr(s,'z') BETWEEN 1 AND 3 OR bit_length(s) = 8", true)]
    public async Task MixedTextFiltersPreserveOrdering(string predicate, bool bounded)
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (id INTEGER, k INTEGER, d DOUBLE, s VARCHAR, needle VARCHAR)", CancellationToken.None);
        var insert = "INSERT INTO t SELECT i, CASE WHEN i % 7 = 0 THEN NULL ELSE i % 3 END, "
            + "CASE WHEN i % 11 = 0 THEN NULL ELSE (i % 5) * 1.0 END, "
            + "CASE WHEN i % 13 = 0 THEN NULL WHEN i % 3 = 0 THEN 'abz' WHEN i % 3 = 1 THEN 'a' ELSE 'zz' END, "
            + "CASE WHEN i % 17 = 0 THEN NULL ELSE 'z' END FROM range("
            + RecordCount.ToString(System.Globalization.CultureInfo.InvariantCulture) + ") r(i)";
        _ = await db.ExecuteSqlAsync(insert, CancellationToken.None);
        var sql = $"SELECT id, k, d FROM t WHERE {predicate} ORDER BY k NULLS FIRST, d DESC NULLS LAST";
        if (bounded)
        {
            sql += " LIMIT 31 OFFSET 17";
        }

        var result = await SqlVectorizedFixture.AssertEquivalentAsync(db, sql, bounded ? TopPlan : SortPlan);
        await Assert.That(result.StartsWith('!')).IsFalse();
    }
}
