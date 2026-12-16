// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures text length operations over Unicode input.</summary>
[MemoryDiagnoser]
public class TextLengthBenchmarks
{
    /// <summary>Counts Unicode scalar values.</summary>
    /// <returns>Query result.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<IReadOnlyDictionary<string, object?>[]> Characters() =>
        new Database().Current.QuerySql("SELECT length('aé😀') AS value FROM range(1000)", CancellationToken.None).ToArrayAsync().AsTask();

    /// <summary>Counts UTF-8 bytes.</summary>
    /// <returns>Query result.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<IReadOnlyDictionary<string, object?>[]> Bytes() =>
        new Database().Current.QuerySql("SELECT strlen('aé😀') AS value FROM range(1000)", CancellationToken.None).ToArrayAsync().AsTask();

    /// <summary>Counts bits without boxing the intermediate byte count.</summary>
    /// <returns>Query result.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<IReadOnlyDictionary<string, object?>[]> Bits() =>
        new Database().Current.QuerySql("SELECT bit_length('aé😀') AS value FROM range(1000)", CancellationToken.None).ToArrayAsync().AsTask();
}
