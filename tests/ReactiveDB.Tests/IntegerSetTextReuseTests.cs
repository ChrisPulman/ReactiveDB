// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks allocation-free reuse of text set lanes.</summary>
public sealed class IntegerSetTextReuseTests
{
    /// <summary>Width of a single-lane key.</summary>
    private const int SingleLane = 1;

    /// <summary>Width of a three-lane key.</summary>
    private const int ThreeLanes = 3;

    /// <summary>Number of probes used to warm the set and call sites.</summary>
    private const int Warmup = 2048;

    /// <summary>Number of probes measured for allocations.</summary>
    private const int Iterations = 4096;

    /// <summary>Number of distinct keys used during the probes.</summary>
    private const int DistinctKeys = 3;

    /// <summary>Repeated warmed text probes reuse the lane key without allocating.</summary>
    /// <param name="width">Number of text lanes in the key.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [NotInParallel]
    [Arguments(SingleLane)]
    [Arguments(ThreeLanes)]
    public async Task WarmedRepeatedTextProbesDoNotAllocate(int width)
    {
        var lanes = new SqlIntegerSetLanes(width);
        string?[] warmupValues = ["alpha", "beta", null];
        string?[] measurementValues = [new string("alpha".AsSpan()), new string("beta".AsSpan()), null];
        var acceptedDuringWarmup = Probe(Warmup, warmupValues);
        var before = GC.GetAllocatedBytesForCurrentThread();
        var acceptedDuringMeasurement = Probe(Iterations, measurementValues);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        await Assert.That(acceptedDuringWarmup).IsEqualTo(DistinctKeys);
        await Assert.That(acceptedDuringMeasurement).IsEqualTo(0);
        await Assert.That(allocated).IsEqualTo(0L);

        // Keep warmup and measurement on the same synchronous call sites.
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        int Probe(int repetitions, string?[] values)
        {
            var accepted = 0;
            for (var iteration = 0; iteration < repetitions; iteration++)
            {
                for (var lane = 0; lane < width; lane++)
                {
                    lanes.SetText(lane, values[(iteration + lane) % DistinctKeys]);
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
