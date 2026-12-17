// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures materialized legacy timestamp decoding.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("INT96 timestamp decoding")]
public class ParquetInt96Benchmarks
{
    /// <summary>Materializes a timestamp from independent wire bytes.</summary>
    /// <returns>The decoded timestamp values.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public object[] Decode() => ParquetPlain.Decode("INT96", Convert.FromHexString("00000000000000008C3D2500"), 1);
}
