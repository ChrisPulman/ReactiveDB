// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures binary text decoding.</summary>
[MemoryDiagnoser]
public class UnbinBenchmarks
{
    /// <summary>Materializes decoded bytes.</summary>
    /// <returns>Projected rows.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<IReadOnlyDictionary<string, object?>[]> Decode() =>
        new Database().Current.QuerySql("SELECT unbin('010000010100001001000011') AS b FROM range(1024) r(i)", CancellationToken.None).ToArrayAsync().AsTask();
}
