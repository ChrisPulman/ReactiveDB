// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Bounds allocations when a malformed compressed page declares a large expansion.</summary>
public sealed class ParquetDecodeAllocationTests
{
    /// <summary>Rejects a one-byte gzip body claiming 16 MiB before allocating the expanded buffer.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task RejectsExpansionBeforeAllocatingPayload()
    {
        const int gzip = 2;
        const int decodedLimit = 4096;
        const long allocationCeiling = 1_048_576;
        var page = Convert.FromHexString("1500158080801015022C1502150015061506000000");
        var limits = new ParquetReadLimits(page.Length, 1, 1, decodedLimit);
        var budget = new ParquetReadBudget(limits);
        long allocated = 0;

        await Assert.That(() =>
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            try
            {
                _ = ParquetPages.DecodeBounded(page, "INT32", 0, false, gzip, (1, budget), CancellationToken.None);
            }
            finally
            {
                allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            }
        }).Throws<InvalidDataException>();

        await Assert.That(budget.Exceeded).IsTrue();
        await Assert.That(allocated).IsLessThan(allocationCeiling);
    }
}
