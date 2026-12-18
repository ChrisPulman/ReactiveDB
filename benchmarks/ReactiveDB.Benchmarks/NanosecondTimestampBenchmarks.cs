// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures precision preserving legacy timestamp conversion.</summary>
[MemoryDiagnoser]
public class NanosecondTimestampBenchmarks
{
    /// <summary>Materializes the converted nanosecond timestamp.</summary>
    /// <returns>The exact timestamp.</returns>
    [Benchmark]
    public NanosecondTimestamp ConvertLegacy()
    {
        const int JulianDay = 108_000_000;
        const long Nanoseconds = 123_456_789;
        return NanosecondTimestamp.FromJulianDay(JulianDay, Nanoseconds, true);
    }
}
