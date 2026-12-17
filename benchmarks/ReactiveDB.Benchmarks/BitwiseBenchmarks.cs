// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures bitwise expressions over integer rows.</summary>
[MemoryDiagnoser]
public class BitwiseBenchmarks
{
    /// <summary>Evaluates bitwise operators across a thousand integers.</summary>
    /// <returns>Result rows.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<IReadOnlyDictionary<string, object?>[]> Bitwise() =>
        new Database().Current.QuerySql(
            "SELECT i & 15 AS bit_and, i | 15 AS bit_or, ~i AS bit_not, xor(i, 15) AS bit_xor, i << 1 AS shifted_left, i >> 1 AS shifted_right FROM range(1000) r(i)",
            CancellationToken.None).ToArrayAsync().AsTask();
}
