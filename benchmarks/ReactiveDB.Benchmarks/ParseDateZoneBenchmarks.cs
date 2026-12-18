// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures materialized timezone timestamp parsing.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("ZoneLength = {ZoneLength}")]
public class ParseDateZoneBenchmarks
{
    /// <summary>Bound query excluding SQL binding and input construction from allocation measurements.</summary>
    private IAsyncEnumerable<IReadOnlyDictionary<string, object?>> _malformed = Array.Empty<IReadOnlyDictionary<string, object?>>().ToAsyncEnumerable();

    /// <summary>Gets or sets the malformed timezone length.</summary>
    [Params(256, 4_096, 65_536)]
    public int ZoneLength { get; set; }

    /// <summary>Builds malformed input outside the measured operation.</summary>
    [GlobalSetup]
    public void Setup() => _malformed = new Database().Current.QuerySql(
        $"SELECT try_strptime('2024 {new string('A', ZoneLength)}','%Y %Z') AS v",
        CancellationToken.None);

    /// <summary>Materializes numeric-offset timestamps.</summary>
    /// <returns>Parsed rows.</returns>
    [Benchmark(Baseline = true)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>[]> Numeric() => new Database().Current.QuerySql(
        "SELECT strptime('2024-01-02 03:04 +02:30','%Y-%m-%d %H:%M %z') AS v FROM range(1024)",
        CancellationToken.None).ToArrayAsync();

    /// <summary>Materializes named-zone timestamps.</summary>
    /// <returns>Parsed rows.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>[]> Named() => new Database().Current.QuerySql(
        "SELECT strptime('2024-07-02 America/New_York','%Y-%m-%d %Z') AS v FROM range(1024)",
        CancellationToken.None).ToArrayAsync();

    /// <summary>Measures allocations while rejecting progressively longer malformed zones.</summary>
    /// <returns>Materialized null result.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>[]> Malformed() => _malformed.ToArrayAsync();

    /// <summary>Materializes a compact timestamp with an adjacent numeric offset.</summary>
    /// <returns>Parsed rows.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>[]> Compact() => new Database().Current.QuerySql(
        "SELECT strptime('20240102T030405+0230','%Y%m%dT%H%M%S%z') AS v FROM range(1024)",
        CancellationToken.None).ToArrayAsync();
}
