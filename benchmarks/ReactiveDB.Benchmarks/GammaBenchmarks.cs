// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures gamma evaluations over numeric rows.</summary>
[MemoryDiagnoser]
public class GammaBenchmarks
{
    /// <summary>Computes gamma and log gamma over a thousand values.</summary>
    /// <returns>Result rows.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<IReadOnlyDictionary<string, object?>[]> Evaluate() =>
        new Database().Current.QuerySql("SELECT gamma(i / 100.0 + 0.5), lgamma(i / 10.0 + 0.5) FROM range(1000) r(i)", CancellationToken.None).ToArrayAsync().AsTask();
}
