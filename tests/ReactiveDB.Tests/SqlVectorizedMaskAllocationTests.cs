// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks allocation-free physical masking of aggregate input lanes.</summary>
public sealed class SqlVectorizedMaskAllocationTests
{
    /// <summary>Kept fixture value.</summary>
    private const long Kept = 7L;

    /// <summary>Excluded fixture value.</summary>
    private const long Excluded = 9L;

    /// <summary>Reading fixture value.</summary>
    private const double Reading = 1.5D;

    /// <summary>Discarded fixture value.</summary>
    private const double Discarded = 2.5D;

    /// <summary>Second fixture value.</summary>
    private const long Second = 2L;

    /// <summary>Third fixture value.</summary>
    private const long Third = 3L;

    /// <summary>Last fixture value.</summary>
    private const int Last = 2;

    /// <summary>Warmed typed copies and synthetic COUNT(*) lanes allocate no memory.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [NotInParallel]
    public async Task WarmedMasksDoNotAllocate()
    {
        const int integerSource = 0;
        const int textSource = 1;
        const int doubleSource = 2;
        const int integerDestination = 3;
        const int textDestination = 4;
        const int doubleDestination = 5;
        const int countDestination = 6;
        const int warmup = 2048;
        const int iterations = 4096;
        using var scan = new SqlVectorizedScan(
        [
            (integerSource, SqlVectorizedKind.Int64),
            (textSource, SqlVectorizedKind.Text),
            (doubleSource, SqlVectorizedKind.Double),
            (-1, SqlVectorizedKind.Int64),
            (-1, SqlVectorizedKind.Text),
            (-1, SqlVectorizedKind.Double),
            (-1, SqlVectorizedKind.Int64),
        ]);
        SqlRecord[] rows = [new(1L, [Kept, "kept", Reading]), new(Second, [null, null, null]), new(Third, [Excluded, "excluded", Discarded])];
        scan.LoadPage(rows, 0);
        int[] selected = [1, 0];
        Probe(warmup);
        var before = GC.GetAllocatedBytesForCurrentThread();
        Probe(iterations);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        await Assert.That(allocated).IsEqualTo(0L);
        await Assert.That(scan.OrderKey(integerDestination, 0)).IsEqualTo((true, Kept));
        await Assert.That(scan.OrderKey(integerDestination, 1).Valid).IsFalse();
        await Assert.That(scan.OrderKey(integerDestination, Last).Valid).IsFalse();
        await Assert.That(scan.OrderKey(doubleDestination, 0)).IsEqualTo((true, BitConverter.DoubleToInt64Bits(Reading)));
        await Assert.That(scan.Texts(textDestination)[0]).IsEqualTo("kept");
        await Assert.That(scan.Texts(textDestination)[1]).IsNull();
        await Assert.That(scan.Texts(textDestination)[2]).IsNull();
        await Assert.That(scan.OrderKey(countDestination, 1)).IsEqualTo((true, 1L));
        await Assert.That(scan.OrderKey(countDestination, Last).Valid).IsFalse();
        await Assert.That(scan.OrderKey(integerSource, Last)).IsEqualTo((true, Excluded));
        await Assert.That(scan.Texts(textSource)[2]).IsEqualTo("excluded");
        scan.Mask(textSource, textDestination, [], CancellationToken.None);
        await Assert.That(scan.Texts(textDestination)[0]).IsNull();
        await Assert.That(scan.OrderKey(textDestination, 0).Valid).IsFalse();

        // Reuse the same synchronous call sites before and during measurement.
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        void Probe(int repetitions)
        {
            for (var iteration = 0; iteration < repetitions; iteration++)
            {
                scan.Mask(integerSource, integerDestination, selected, CancellationToken.None);
                scan.Mask(textSource, textDestination, selected, CancellationToken.None);
                scan.Mask(doubleSource, doubleDestination, selected, CancellationToken.None);
                scan.Mask(-1, countDestination, selected, CancellationToken.None);
            }
        }
    }
}
