// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures JSON inspection.</summary>
[MemoryDiagnoser]
public class JsonInspectBenchmarks
{
    /// <summary>Inspects JSON across a thousand rows.</summary>
    /// <returns>Result rows.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<IReadOnlyDictionary<string, object?>[]> Count() =>
        new Database().Current.QuerySql("SELECT json_type('[1,2]') AS value FROM range(1000) r(i)", CancellationToken.None).ToArrayAsync().AsTask();
}
