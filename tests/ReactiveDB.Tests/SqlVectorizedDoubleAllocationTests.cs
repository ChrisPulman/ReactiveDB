// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks allocation behavior of mixed floating point grouping keys.</summary>
public sealed class SqlVectorizedDoubleAllocationTests
{
    /// <summary>Checks warmed mixed numeric span probes allocate no managed memory.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [NotInParallel]
    public async Task RepeatedDoubleAndIntegerLookupDoesNotAllocate()
    {
        const int iterations = 20_000;
        const int groupValue = 37;
        const double doubleValue = 123.5;
        const long integerValue = long.MaxValue - 17;
        SqlGroupCell[] retained = [new(BitConverter.DoubleToInt64Bits(doubleValue), null), new(integerValue, null)];
        SqlGroupCell[] probe = [new(BitConverter.DoubleToInt64Bits(doubleValue), null), new(integerValue, null)];
        var groups = new Dictionary<SqlGroupCell[], int>(new SqlGroupCell.Comparer([true, false])) { [retained] = groupValue };
        var alternate = groups.GetAlternateLookup<ReadOnlySpan<SqlGroupCell>>();
        var warmup = Probe(iterations);
        var before = GC.GetAllocatedBytesForCurrentThread();
        var sum = Probe(iterations);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        await Assert.That(warmup).IsEqualTo(iterations * groupValue);
        await Assert.That(sum).IsEqualTo(iterations * groupValue);
        await Assert.That(allocated).IsEqualTo(0L);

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
