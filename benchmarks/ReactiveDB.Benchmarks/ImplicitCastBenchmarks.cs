// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures type-only implicit conversion binding and enumeration.</summary>
[MemoryDiagnoser]
public class ImplicitCastBenchmarks
{
    /// <summary>Queries a conversion across a thousand typed rows.</summary>
    /// <returns>Result rows.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<IReadOnlyDictionary<string, object?>[]> Functions() =>
        new Database().Current.QuerySql("SELECT can_cast_implicitly(CAST(i AS INTEGER), NULL::BIGINT) AS value FROM range(1000) r(i)", CancellationToken.None).ToArrayAsync().AsTask();
}
