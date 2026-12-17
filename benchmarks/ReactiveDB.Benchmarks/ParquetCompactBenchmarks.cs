// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures materialized compact metadata decoding.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Compact metadata")]
public class ParquetCompactBenchmarks
{
    /// <summary>Materializes a metadata structure.</summary>
    /// <returns>Decoded fields.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Dictionary<int, object> Read()
    {
        var offset = 0;
        return ParquetCompact.Read(Convert.FromHexString("150200"), ref offset);
    }
}
