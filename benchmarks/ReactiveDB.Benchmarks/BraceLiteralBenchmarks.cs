// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures nested record materialization through SQL.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Nested map and record literals")]
public class BraceLiteralBenchmarks
{
    /// <summary>Reusable database.</summary>
    private readonly Database _database = new();

    /// <summary>Projects nested fields over a sequence.</summary>
    /// <returns>Materialized results.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task<IReadOnlyDictionary<string, object?>[]> Project() =>
        _database.Current.QuerySql("SELECT MAP {i: {x: i}}[i] AS item FROM range(128) r(i)", CancellationToken.None).ToArrayAsync().AsTask();
}
