// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares ordinary and escaped output alias binding and ordering.</summary>
[MemoryDiagnoser]
public class QuotedAliasBenchmarks
{
    /// <summary>Binds and sorts an ordinary output label.</summary>
    /// <returns>First sorted row.</returns>
    [Benchmark(Baseline = true)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>> Ordinary() => new Database().Current.QuerySql(
        "SELECT i AS value FROM range(32) t(i) ORDER BY value DESC",
        CancellationToken.None).FirstAsync();

    /// <summary>Binds and sorts a label containing spaces and an escaped quote.</summary>
    /// <returns>First sorted row.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>> Quoted() => new Database().Current.QuerySql(
        "SELECT i AS \"a \"\"quoted\"\" value\" FROM range(32) t(i) ORDER BY \"a \"\"quoted\"\" value\" DESC",
        CancellationToken.None).FirstAsync();
}
