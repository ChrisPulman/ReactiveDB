// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures reusable typed SQL value bindings.</summary>
[MemoryDiagnoser]
public class SqlParametersBenchmarks
{
    /// <summary>Reusable prepared scalar projection.</summary>
    private static readonly SqlParameterTemplate Template = SqlParameters.Prepare("SELECT ? AS value FROM range(1000)");

    /// <summary>Pinned empty catalog.</summary>
    private static readonly DatabaseSnapshot Snapshot = new Database().Current;

    /// <summary>Binds and materializes a parameterized projection.</summary>
    /// <returns>All projected values.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<IReadOnlyDictionary<string, object?>[]> BindAndQuery() => Template.Bind("parameter").Query(Snapshot).ToArrayAsync().AsTask();
}
