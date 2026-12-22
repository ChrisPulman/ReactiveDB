// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks quotient and remainder validity masks across reused batches and tails.</summary>
public sealed class BatchQuotientMaskTests
{
    /// <summary>Input count spanning several batches with a short final batch.</summary>
    private const int RowCount = 4099;

    /// <summary>Repeated executions exercise reused validity buffers.</summary>
    private const int Passes = 2;

    /// <summary>Projects nullable integer and long quotients and remainders with zero divisors.</summary>
    private const string Projection = "SELECT a // k AS q, a % k AS r, b // k AS wide_q, b % k AS wide_r FROM t";

    /// <summary>Lowered projection following a selection.</summary>
    private const string Filtered = "scan, filter, computed projection";

    /// <summary>Checks multiple masks and filtered tails on all execution paths without hidden errors.</summary>
    /// <param name="filter">Row selection applied before arithmetic projection.</param>
    /// <param name="operators">Expected lowered operators.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("", "scan, computed projection")]
    [Arguments(" WHERE g = 1", Filtered)]
    [Arguments(" WHERE b > 2000000000", Filtered)]
    public async Task NullableDivisionMatchesAcrossBatches(string filter, string operators)
    {
        var database = await SqlVectorizedFixture.CreateAsync(RowCount);
        for (var pass = 0; pass < Passes; pass++)
        {
            var result = await SqlVectorizedFixture.AssertEquivalentAsync(database, $"{Projection}{filter}", operators);
            await Assert.That(result.StartsWith('!')).IsFalse();
            await Assert.That(result.Length > 0).IsTrue();
        }
    }
}
