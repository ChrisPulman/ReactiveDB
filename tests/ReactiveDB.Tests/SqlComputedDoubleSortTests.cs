// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks ordered computed DOUBLE keys against row execution.</summary>
public sealed class SqlComputedDoubleSortTests
{
    /// <summary>Number of source rows.</summary>
    private const int RowCount = 8;

    /// <summary>Full-sort lowering plan.</summary>
    private const string SortPlan = "scan, sort, computed projection";

    /// <summary>Division produces nonfinite values, signed zeros and null keys in either ordering direction.</summary>
    /// <param name="direction">Sort direction.</param>
    /// <param name="nulls">Null placement.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("ASC", "FIRST")]
    [Arguments("ASC", "LAST")]
    [Arguments("DESC", "FIRST")]
    [Arguments("DESC", "LAST")]
    public async Task DivisionAliasOrdersSpecialValues(string direction, string nulls)
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE t (id INTEGER, numerator DOUBLE, denominator DOUBLE)", CancellationToken.None);
        _ = await database.ExecuteSqlAsync(
            "INSERT INTO t VALUES (1,-1e0,0e0),(2,-2e0,1e0),(3,CAST('-0' AS DOUBLE),1e0),(4,0e0,1e0),"
            + " (5,2e0,1e0),(6,1e0,0e0),(7,0e0,0e0),(8,NULL,1e0)",
            CancellationToken.None);
        var sql = $"SELECT id, numerator / denominator AS quotient FROM t ORDER BY quotient {direction} NULLS {nulls}";
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(database, sql, SortPlan);
        await Assert.That(result.StartsWith('!')).IsFalse();
        await Assert.That(result.AsSpan().Count('\n')).IsEqualTo(RowCount);
        await Assert.That(result).Contains("quotient=Double:-Infinity;");
        await Assert.That(result).Contains("quotient=Double:Infinity;");
        await Assert.That(result).Contains("quotient=Double:NaN;");
        await Assert.That(result).Contains("quotient=:;");
    }
}
