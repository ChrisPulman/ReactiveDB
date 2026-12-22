// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks portability of comparisons between SQLite columns.</summary>
public sealed class SqliteNumericCheckAffinityTests
{
    /// <summary>Retains comparisons only when both affinities and observed destination types are compatible.</summary>
    /// <param name="leftType">SQLite declaration for the left column.</param>
    /// <param name="leftSample">Observed left storage value.</param>
    /// <param name="rightType">SQLite declaration for the right column.</param>
    /// <param name="rightSample">Observed right storage value.</param>
    /// <param name="expected">Expected imported declaration and constraint.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("INTEGER", 1L, "NUMERIC", 2L, "a BIGINT, b BIGINT, CHECK (\"a\" < \"b\")")]
    [Arguments("NUMERIC", 1L, "INTEGER", 2L, "a BIGINT, b BIGINT, CHECK (\"a\" < \"b\")")]
    [Arguments("REAL", 1.5D, "REAL", 2.5D, "a DOUBLE, b DOUBLE, CHECK (\"a\" < \"b\")")]
    [Arguments("INTEGER", 1L, "REAL", 2.5D, "a BIGINT, b DOUBLE")]
    [Arguments("REAL", 1.5D, "INTEGER", 2L, "a DOUBLE, b BIGINT")]
    [Arguments("INTEGER", 1L, "NUMERIC", 2.5D, "a BIGINT, b DOUBLE")]
    [Arguments("TEXT", "1", "INTEGER", 2L, "a VARCHAR, b BIGINT")]
    [Arguments("INTEGER", 1L, "TEXT", "2", "a BIGINT, b VARCHAR")]
    public async Task ColumnComparisonRequiresCompatibleAffinityAndStorage(string leftType, object leftSample, string rightType, object rightSample, string expected)
    {
        const int rootPage = 2;
        var plan = new SqliteImportPlan(new("table", "readings", "readings", rootPage, $"CREATE TABLE readings(a {leftType}, b {rightType}, CHECK(a < b))"));
        SqliteStorageProfile left = default;
        SqliteStorageProfile right = default;
        left.Observe(leftSample);
        right.Observe(rightSample);

        var declaration = plan.Declaration([left, right], []);

        await Assert.That(declaration).IsEqualTo(expected);
    }
}
