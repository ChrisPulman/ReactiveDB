// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks null-safe integer identity filters across execution paths.</summary>
public sealed class SqlVectorizedIntegerIdentityTests
{
    /// <summary>Checks nulls, equal and unequal values, and integer boundaries.</summary>
    /// <param name="predicate">Identity filter with a column on the left.</param>
    /// <param name="count">Expected number of matching rows.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("NULL IS DISTINCT FROM a", 5)]
    [Arguments("0 IS NOT DISTINCT FROM a", 1)]
    [Arguments("a IS DISTINCT FROM NULL", 5)]
    [Arguments("a IS NOT DISTINCT FROM NULL", 2)]
    [Arguments("a IS DISTINCT FROM -2147483648", 6)]
    [Arguments("a IS NOT DISTINCT FROM -2147483648", 1)]
    [Arguments("a IS DISTINCT FROM 2147483647", 6)]
    [Arguments("a IS NOT DISTINCT FROM 2147483647", 1)]
    [Arguments("a IS DISTINCT FROM 0", 6)]
    [Arguments("a IS NOT DISTINCT FROM 42", 0)]
    [Arguments("b IS DISTINCT FROM NULL", 5)]
    [Arguments("b IS NOT DISTINCT FROM NULL", 2)]
    [Arguments("b IS DISTINCT FROM -9223372036854775808", 6)]
    [Arguments("b IS NOT DISTINCT FROM -9223372036854775808", 1)]
    [Arguments("b IS DISTINCT FROM 9223372036854775807", 6)]
    [Arguments("b IS NOT DISTINCT FROM 9223372036854775807", 1)]
    [Arguments("b IS NOT DISTINCT FROM 0", 1)]
    [Arguments("NOT (a IS DISTINCT FROM NULL)", 2)]
    [Arguments("NOT (a IS NOT DISTINCT FROM -2147483648)", 6)]
    [Arguments("NOT (b IS DISTINCT FROM 9223372036854775807)", 1)]
    [Arguments("NOT (b IS NOT DISTINCT FROM NULL)", 5)]
    public async Task BoundaryCounts(string predicate, int count)
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (a INTEGER, b BIGINT)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync(
            "INSERT INTO t VALUES (NULL,NULL), (-2147483648,-9223372036854775808), "
            + "(2147483647,9223372036854775807), (0,0), (-1,-1), (1,1), (NULL,NULL)", CancellationToken.None);
        var actual = await SqlVectorizedFixture.AssertEquivalentAsync(
            db,
            $"SELECT COUNT(*) AS n FROM t WHERE {predicate}",
            SqlVectorizedFixture.FilteredAggregate);
        await Assert.That(actual).IsEqualTo($"n=Int64:{count};\n");
    }

    /// <summary>Checks identity filtering over multiple scan batches.</summary>
    /// <param name="predicate">Identity filter with a column on the left.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("a IS DISTINCT FROM 0")]
    [Arguments("a IS NOT DISTINCT FROM 0")]
    [Arguments("a IS DISTINCT FROM NULL")]
    [Arguments("a IS NOT DISTINCT FROM NULL")]
    [Arguments("b IS DISTINCT FROM 9223372036854775807")]
    [Arguments("b IS NOT DISTINCT FROM 9223372036854775807")]
    [Arguments("NOT (a IS DISTINCT FROM 0)")]
    [Arguments("NOT (b IS NOT DISTINCT FROM NULL)")]
    public async Task GeneratedBatches(string predicate)
    {
        const int size = 5000;
        var db = await SqlVectorizedFixture.CreateAsync(size);
        var actual = await SqlVectorizedFixture.AssertEquivalentAsync(
            db,
            $"SELECT a, b FROM t WHERE {predicate}",
            "scan, filter, projection");
        await Assert.That(actual.StartsWith('!')).IsFalse();
        await Assert.That(actual.Length > 0).IsTrue();
    }
}
