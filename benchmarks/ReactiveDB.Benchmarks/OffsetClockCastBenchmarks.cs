// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures SQL clock cast materialization.</summary>
[MemoryDiagnoser]
public class OffsetClockCastBenchmarks
{
    /// <summary>Materializes both clock cast directions.</summary>
    /// <returns>The converted clock row.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>> Casts() =>
        new Database().Current.QuerySql("SELECT TIMETZ '12:34:56.123456-05:30'::TIME AS local, TIME '12:34:56.123456'::TIMETZ AS zoned", CancellationToken.None).SingleAsync();
}
