// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures materialization of a physical page.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Physical column page")]
public class ParquetPagesBenchmarks
{
    /// <summary>Gzip compression identifier.</summary>
    private const int GzipCodec = 2;

    /// <summary>Stored data for one integer, prepared outside the timed methods.</summary>
    private readonly byte[] _plain = Convert.FromHexString("1500150815082C150215001506150600002A000000");

    /// <summary>Gzip page containing the same integer.</summary>
    private readonly byte[] _gzip = Convert.FromHexString("1500150815362C150215001506150600001F8B0800000000000003010400FBFF2A0000004690CBEE04000000");

    /// <summary>Materializes a wire page.</summary>
    /// <returns>Decoded physical values.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public object?[] Decode() =>
        ParquetPages.Decode(_plain, "INT32", 0, false, 0, 1, default);

    /// <summary>Materializes a Gzip page.</summary>
    /// <returns>Decoded physical values.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public object?[] DecodeGzip() =>
        ParquetPages.Decode(_gzip, "INT32", 0, false, GzipCodec, 1, default);
}
