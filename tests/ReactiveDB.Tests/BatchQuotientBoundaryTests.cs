// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks mixed-width division boundary behavior.</summary>
public sealed class BatchQuotientBoundaryTests
{
    /// <summary>Promotes the divisor before taking an exact signed remainder.</summary>
    /// <param name="type">Source integer type.</param>
    /// <param name="minimum">Minimum representable value.</param>
    /// <param name="result">Expected result width.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("BIGINT", "-9223372036854775808", "Int64")]
    [Arguments("INTEGER", "-2147483648", "Int32")]
    public async Task MixedWidthMinimumRemainder(string type, string minimum, string result)
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync($"CREATE TABLE t (a {type}, b SMALLINT)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync($"INSERT INTO t VALUES ({minimum}, -1)", CancellationToken.None);
        var actual = await SqlVectorizedFixture.AssertEquivalentAsync(db, "SELECT a % b AS r FROM t", "scan, computed projection");
        await Assert.That(actual).IsEqualTo($"r={result}:0;\n");
    }
}
