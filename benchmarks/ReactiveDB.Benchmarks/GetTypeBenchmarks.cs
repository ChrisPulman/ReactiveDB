// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures logical type inspection materialization.</summary>
[MemoryDiagnoser]
public class GetTypeBenchmarks
{
    /// <summary>Materializes descriptors over a thousand source rows.</summary>
    /// <returns>Actual type descriptor result rows.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<IReadOnlyDictionary<string, object?>[]> Inspect() =>
        new Database().Current.QuerySql("SELECT get_type(i) AS value FROM range(1000) r(i)", CancellationToken.None).ToArrayAsync().AsTask();
}
