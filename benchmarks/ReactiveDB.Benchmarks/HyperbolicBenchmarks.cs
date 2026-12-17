// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures hyperbolic functions over integer rows.</summary>
[MemoryDiagnoser]
public class HyperbolicBenchmarks
{
    /// <summary>Computes hyperbolic functions across a thousand integers.</summary>
    /// <returns>Result rows.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<IReadOnlyDictionary<string, object?>[]> Functions() =>
        new Database().Current.QuerySql("SELECT sinh(i),cosh(i),tanh(i),asinh(i),acosh(i),atanh(i/1000.0) AS value FROM range(1000) r(i)", CancellationToken.None).ToArrayAsync().AsTask();
}
