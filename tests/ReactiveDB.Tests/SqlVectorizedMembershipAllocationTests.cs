// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks warmed typed membership kernels allocate no memory per lane.</summary>
public sealed class SqlVectorizedMembershipAllocationTests
{
    /// <summary>Probes integer, text and double batches with full and selected physical lanes.</summary>
    /// <param name="negated">Whether NOT IN is evaluated.</param>
    /// <param name="selected">Whether a physical selection is supplied.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [NotInParallel]
    [Arguments(false, false)]
    [Arguments(false, true)]
    [Arguments(true, false)]
    [Arguments(true, true)]
    public async Task WarmedMembershipDoesNotAllocate(bool negated, bool selected)
    {
        const int warmup = 2048;
        const int iterations = 4096;
        const int doubleSlot = 2;
        const long second = 2L;
        const long missing = 3L;
        using var scan = new SqlVectorizedScan([(0, SqlVectorizedKind.Int64), (1, SqlVectorizedKind.Text), (doubleSlot, SqlVectorizedKind.Double)]);
        SqlRecord[] rows = [new(1L, [1L, "one", 1D]), new(second, [second, "two", (double)second]), new(missing, [null, null, null])];
        scan.LoadPage(rows, 0);
        var integers = new SqlVectorMembership(negated);
        integers.Add(1L);
        var texts = new SqlVectorMembership(negated);
        texts.Add("one");
        var doubles = new SqlVectorMembership(negated);
        doubles.AddDouble(1D);
        SqlVectorMembership[] predicates = [integers, texts, doubles];
        var destination = new int[rows.Length];
        int[] selection = [2, 1, 0];
        var input = selected ? selection.AsMemory() : (ReadOnlyMemory<int>?)null;
        var count = Probe(warmup);
        var before = GC.GetAllocatedBytesForCurrentThread();
        count += Probe(iterations);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        await Assert.That(count).IsEqualTo((warmup + iterations) * predicates.Length);
        await Assert.That(allocated).IsEqualTo(0L);

        // Keep warmup and measurement on the same synchronous kernel call sites.
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        int Probe(int repetitions)
        {
            var total = 0;
            for (var iteration = 0; iteration < repetitions; iteration++)
            {
                for (var slot = 0; slot < predicates.Length; slot++)
                {
                    total += predicates[slot].Filter(scan, slot, input, destination, CancellationToken.None);
                }
            }

            return total;
        }
    }
}
