// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures logarithms over integer rows.</summary>
[MemoryDiagnoser]
public class LogarithmsBenchmarks
{
    /// <summary>Computes logarithms across a thousand integers.</summary>
    /// <returns>Result rows.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<IReadOnlyDictionary<string, object?>[]> Logarithms() =>
        new Database().Current.QuerySql("SELECT log2(i+1) AS value FROM range(1000) r(i)", CancellationToken.None).ToArrayAsync().AsTask();
}
