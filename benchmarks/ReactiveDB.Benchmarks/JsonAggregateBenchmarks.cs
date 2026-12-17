// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Materializes JSON aggregate results.</summary>
[MemoryDiagnoser]
public class JsonAggregateBenchmarks
{
    /// <summary>Collects a generated series as JSON.</summary>
    /// <returns>Materialized query rows.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>[]> Array() =>
        new Database().Current.QuerySql("SELECT json_group_array(i) FROM range(1000) t(i)", CancellationToken.None).ToArrayAsync();
}
