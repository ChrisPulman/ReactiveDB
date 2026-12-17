// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares named extraction with dynamic field resolution.</summary>
[MemoryDiagnoser]
public class IntervalFieldBenchmarks
{
    /// <summary>Uses a prebound interval field.</summary>
    /// <returns>Query result.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>> Named() =>
        new Database().Current.QuerySql("SELECT sum(hour(INTERVAL '27 hours')) FROM range(1024)", CancellationToken.None).SingleAsync();

    /// <summary>Resolves a text unit.</summary>
    /// <returns>Query result.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>> Dynamic() =>
        new Database().Current.QuerySql("SELECT sum(date_part('hour', INTERVAL '27 hours')) FROM range(1024)", CancellationToken.None).SingleAsync();
}
