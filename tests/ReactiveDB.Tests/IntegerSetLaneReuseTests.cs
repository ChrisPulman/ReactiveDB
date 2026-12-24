// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks allocation-free reuse of integer set lanes.</summary>
public sealed class IntegerSetLaneReuseTests
{
    /// <summary>Width of a single-lane key.</summary>
    private const int SingleLane = 1;

    /// <summary>Width of a two-lane key.</summary>
    private const int TwoLanes = 2;

    /// <summary>Width of a four-lane key.</summary>
    private const int FourLanes = 4;

    /// <summary>Number of probes used to warm the set and call sites.</summary>
    private const int Warmup = 2048;

    /// <summary>Number of probes measured for allocations.</summary>
    private const int Iterations = 4096;

    /// <summary>Number of distinct keys used during the probes.</summary>
    private const int DistinctKeys = 2;

    /// <summary>Value of the first probe key.</summary>
    private const long FirstBits = 0L;

    /// <summary>Value of the alternate probe key.</summary>
    private const long AlternateBits = 1L;

    /// <summary>Repeated warmed probes reuse the lane key without allocating.</summary>
    /// <param name="width">Number of integer lanes in the key.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [NotInParallel]
    [Arguments(SingleLane)]
    [Arguments(TwoLanes)]
    [Arguments(FourLanes)]
    public async Task WarmedRepeatedProbesDoNotAllocate(int width)
    {
        var lanes = new SqlIntegerSetLanes(width);
        var key = lanes.Key;
        var acceptedDuringWarmup = Probe(Warmup);
        var before = GC.GetAllocatedBytesForCurrentThread();
        var acceptedDuringMeasurement = Probe(Iterations);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        await Assert.That(acceptedDuringWarmup).IsEqualTo(DistinctKeys);
        await Assert.That(acceptedDuringMeasurement).IsEqualTo(0);
        await Assert.That(allocated).IsEqualTo(0L);

        // Keep warmup and measurement on the same synchronous call sites.
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        int Probe(int repetitions)
        {
            var accepted = 0;
            for (var iteration = 0; iteration < repetitions; iteration++)
            {
                var alternate = (iteration & 1) != 0;
                for (var lane = 0; lane < key.Length; lane++)
                {
                    key[lane] = (lane != key.Length - 1 || !alternate, alternate ? AlternateBits : FirstBits);
                }

                if (lanes.Accept())
                {
                    accepted++;
                }
            }

            return accepted;
        }
    }
}
