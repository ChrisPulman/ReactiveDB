// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks allocation behavior of retained tuple group lookups.</summary>
public sealed class SqlGroupLookupAllocationTests
{
    /// <summary>Checks warmed span lookups retain a fixed allocation budget.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [NotInParallel]
    public async Task RepeatedLongTextAndBigIntegerLookupDoesNotAllocatePerProbe()
    {
        const int textLength = 4096;
        const long integerOffset = 17;
        const int groupValue = 37;
        const int iterations = 20_000;
        const int samples = 16;
        const long allocationBudget = 1024;
        var retainedText = $"{new string('x', textLength)} retained group";
        SqlGroupCell[] retained = [new(null, retainedText), new(long.MaxValue - integerOffset, null)];
        SqlGroupCell[] probe = [new(null, new string(retainedText.AsSpan())), new(long.MaxValue - integerOffset, null)];
        var groups = new Dictionary<SqlGroupCell[], int>(new SqlGroupCell.Comparer()) { [retained] = groupValue };
        var alternate = groups.GetAlternateLookup<ReadOnlySpan<SqlGroupCell>>();

        // Charge every sample to the same budget, amortizing one-time runtime initialization.
        var sum = Probe(iterations);
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var sample = 0; sample < samples; sample++)
        {
            sum += Probe(iterations);
        }

        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        await Assert.That(sum).IsEqualTo((samples + 1) * iterations * groupValue);
        await Assert.That(allocated).IsLessThanOrEqualTo(samples * allocationBudget);

        // Warm the exact same loop and lookup call site before sampling the thread counter.
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        int Probe(int count)
        {
            var total = 0;
            for (var index = 0; index < count; index++)
            {
                total += alternate[probe.AsSpan()];
            }

            return total;
        }
    }
}
