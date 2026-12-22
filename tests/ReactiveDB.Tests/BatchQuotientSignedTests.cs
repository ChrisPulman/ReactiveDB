// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks signed integer quotient and remainder across execution paths.</summary>
public sealed class BatchQuotientSignedTests
{
    /// <summary>Checks truncation, signed remainders, zero divisors, and null propagation for each signed width.</summary>
    /// <param name="type">SQL column type.</param>
    /// <param name="resultType">Expected CLR result type.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("TINYINT", "SByte")]
    [Arguments("SMALLINT", "Int16")]
    [Arguments("INTEGER", "Int32")]
    [Arguments("BIGINT", "Int64")]
    public async Task SameWidthColumns(string type, string resultType)
    {
        const string plan = "scan, computed projection";
        const string insert = "INSERT INTO t VALUES (7,3),(-7,3),(7,-3),(-7,-3),(0,3),(7,0),(NULL,3),(7,NULL)";
        const string sql = "SELECT a // b AS q, a % b AS r FROM t";
        var db = new Database();
        _ = await db.ExecuteSqlAsync($"CREATE TABLE t (a {type}, b {type})", CancellationToken.None);
        _ = await db.ExecuteSqlAsync(insert, CancellationToken.None);

        var result = await SqlVectorizedFixture.AssertEquivalentAsync(db, sql, plan);
        await Assert.That(result.StartsWith('!')).IsFalse();
        var expected = $"q={resultType}:2;r={resultType}:1;\nq={resultType}:-2;r={resultType}:-1;\nq={resultType}:-2;r={resultType}:1;\n"
            + $"q={resultType}:2;r={resultType}:-1;\nq={resultType}:0;r={resultType}:0;\nq=:;r=:;\nq=:;r=:;\nq=:;r=:;\n";
        await Assert.That(result).IsEqualTo(expected);
    }
}
