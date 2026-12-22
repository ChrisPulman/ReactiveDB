// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks deferred integer quotient evaluation for selected rows.</summary>
public sealed class BatchQuotientPagingTests
{
    /// <summary>Plan for a filtered computed projection.</summary>
    private const string FilteredPlan = "scan, filter, computed projection";

    /// <summary>Plan for an unfiltered computed projection with paging.</summary>
    private const string PagedPlan = "scan, computed projection";

    /// <summary>Rendered overflow reported by the execution fixture.</summary>
    private const string Overflow = "!OverflowException";

    /// <summary>Excludes overflow lanes by filter, offset and limit, and reports overflow when selected.</summary>
    /// <param name="type">Signed storage type.</param>
    /// <param name="minimum">Minimum value of the storage type.</param>
    /// <param name="valueType">Expected CLR result type.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("INTEGER", "-2147483648", "Int32")]
    [Arguments("BIGINT", "-9223372036854775808", "Int64")]
    public async Task OnlySelectedQuotientsCanOverflow(string type, string minimum, string valueType)
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync($"CREATE TABLE t (id INTEGER, a {type}, b {type})", CancellationToken.None);
        _ = await db.ExecuteSqlAsync($"INSERT INTO t VALUES (0, 8, 2), (1, CAST('{minimum}' AS {type}), -1), (2, 8, 2)", CancellationToken.None);

        var expected = $"v={valueType}:4;\n";
        var filtered = await SqlVectorizedFixture.AssertEquivalentAsync(db, "SELECT a // b AS v FROM t WHERE id = 0", FilteredPlan);
        await Assert.That(filtered).IsEqualTo(expected);
        var skipped = await SqlVectorizedFixture.AssertEquivalentAsync(db, "SELECT a // b AS v FROM t LIMIT 1 OFFSET 2", PagedPlan);
        await Assert.That(skipped).IsEqualTo(expected);
        var limited = await SqlVectorizedFixture.AssertEquivalentAsync(db, "SELECT a // b AS v FROM t LIMIT 1", PagedPlan);
        await Assert.That(limited).IsEqualTo(expected);
        var selected = await SqlVectorizedFixture.AssertEquivalentAsync(db, "SELECT a // b AS v FROM t WHERE id = 1", FilteredPlan);
        await Assert.That(selected).IsEqualTo(Overflow);
    }
}
