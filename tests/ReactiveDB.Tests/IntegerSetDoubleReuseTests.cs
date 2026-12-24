// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks allocation-free reuse of double set lanes.</summary>
public sealed class IntegerSetDoubleReuseTests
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
    private const int DistinctKeys = 4;

    /// <summary>Finite value included in the probe keys.</summary>
    private const double SampleValue = 1.5;

    /// <summary>NaN representation distinct from the runtime's canonical NaN.</summary>
    private const long AlternateNaNBits = 0x7ff8000000000001L;

    /// <summary>Repeated warmed double probes reuse the lane key without allocating.</summary>
    /// <param name="width">Number of double lanes in the key.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [NotInParallel]
    [Arguments(SingleLane)]
    [Arguments(TwoLanes)]
    [Arguments(FourLanes)]
    public async Task WarmedRepeatedDoubleProbesDoNotAllocate(int width)
    {
        var lanes = new SqlIntegerSetLanes(width);
        (bool Valid, long Bits)[] warmupValues =
        [
            (true, BitConverter.DoubleToInt64Bits(SampleValue)),
            (true, BitConverter.DoubleToInt64Bits(0.0)),
            (true, BitConverter.DoubleToInt64Bits(double.NaN)),
            (false, 0),
        ];
        (bool Valid, long Bits)[] measurementValues =
        [
            (true, BitConverter.DoubleToInt64Bits(SampleValue)),
            (true, BitConverter.DoubleToInt64Bits(-0.0)),
            (true, AlternateNaNBits),
            (false, 1),
        ];
        var acceptedDuringWarmup = Probe(Warmup, warmupValues);
        var before = GC.GetAllocatedBytesForCurrentThread();
        var acceptedDuringMeasurement = Probe(Iterations, measurementValues);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        await Assert.That(acceptedDuringWarmup).IsEqualTo(DistinctKeys);
        await Assert.That(acceptedDuringMeasurement).IsEqualTo(0);
        await Assert.That(allocated).IsEqualTo(0L);

        // Keep warmup and measurement on the same synchronous call sites.
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        int Probe(int repetitions, (bool Valid, long Bits)[] values)
        {
            var accepted = 0;
            for (var iteration = 0; iteration < repetitions; iteration++)
            {
                for (var lane = 0; lane < width; lane++)
                {
                    var value = values[(iteration + lane) % DistinctKeys];
                    lanes.SetDouble(lane, value.Valid, value.Bits);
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
