// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks lowered DOUBLE identity predicates against the row engine.</summary>
public sealed class SqlVectorizedDoubleIdentityTests
{
    /// <summary>Nullable and nonfinite DOUBLE values preserve identity semantics across batches.</summary>
    /// <param name="literal">Right operand of the identity predicate.</param>
    /// <param name="negated">Whether equality of identity is requested.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("0", false)]
    [Arguments("0", true)]
    [Arguments("1.5", false)]
    [Arguments("1.5", true)]
    [Arguments("NULL", false)]
    [Arguments("NULL", true)]
    [Arguments("CAST('NaN' AS DOUBLE)", false)]
    [Arguments("CAST('NaN' AS DOUBLE)", true)]
    [Arguments("CAST('Infinity' AS DOUBLE)", false)]
    [Arguments("CAST('Infinity' AS DOUBLE)", true)]
    [Arguments("CAST('-Infinity' AS DOUBLE)", false)]
    [Arguments("CAST('-Infinity' AS DOUBLE)", true)]
    public async Task ColumnIdentityMatchesRowEngine(string literal, bool negated)
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE t (d DOUBLE)", CancellationToken.None);
        _ = await database.ExecuteSqlAsync(
            "INSERT INTO t SELECT CASE i % 8 WHEN 0 THEN NULL WHEN 1 THEN 0.0 WHEN 2 THEN -0.0 "
            + "WHEN 3 THEN 1.5 WHEN 4 THEN -2.5 WHEN 5 THEN CAST('NaN' AS DOUBLE) "
            + "WHEN 6 THEN CAST('Infinity' AS DOUBLE) ELSE CAST('-Infinity' AS DOUBLE) END FROM range(5000) r(i)",
            CancellationToken.None);
        var identity = negated ? "IS NOT DISTINCT FROM" : "IS DISTINCT FROM";
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(
            database,
            $"SELECT COUNT(*) AS c FROM t WHERE d {identity} {literal}",
            SqlVectorizedFixture.FilteredAggregate);
        await Assert.That(result.StartsWith('!')).IsFalse();
    }
}
