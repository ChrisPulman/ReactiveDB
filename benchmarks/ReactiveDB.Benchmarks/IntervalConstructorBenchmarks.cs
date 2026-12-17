// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures per-row interval construction.</summary>
[MemoryDiagnoser]
public class IntervalConstructorBenchmarks
{
    /// <summary>Constructs microsecond intervals from generated seconds.</summary>
    /// <returns>Result row count.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<int> Seconds() => new Database().Current.QuerySql("SELECT to_seconds(i) FROM range(1024) t(i)", CancellationToken.None).CountAsync();
}
