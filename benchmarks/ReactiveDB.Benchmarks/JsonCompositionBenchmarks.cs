// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures materialization of composed JSON documents.</summary>
[MemoryDiagnoser]
public class JsonCompositionBenchmarks
{
    /// <summary>Materializes nested constructors over generated input.</summary>
    /// <returns>The number of materialized rows.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> Compose() => new Database().ExecuteSqlAsync(
        "CREATE TABLE composed AS SELECT json_array(json_object('value', i), to_json([i])) AS v FROM range(1024) r(i)",
        CancellationToken.None);
}
