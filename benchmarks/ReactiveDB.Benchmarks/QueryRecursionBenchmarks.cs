// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures materialization of explicitly typed ordinary and keyed recursive telemetry.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Typed recursive telemetry")]
public class QueryRecursionBenchmarks
{
    /// <summary>Number of independently advancing sensors.</summary>
    private const int SensorCount = 64;

    /// <summary>Number of readings generated per sensor.</summary>
    private const int Generations = 16;

    /// <summary>Stable catalog used for generated telemetry.</summary>
    private static readonly DatabaseSnapshot Snapshot = new Database().Current;

    /// <summary>Shared seed and step with explicit INTEGER and DOUBLE types.</summary>
    private static readonly string Body = $"(SELECT CAST(i AS INTEGER) AS sensor, CAST(1 AS INTEGER) AS tick, CAST(20 AS DOUBLE) AS temperature FROM range({SensorCount}) s(i) "
        + $"UNION ALL SELECT sensor, CAST(tick + 1 AS INTEGER) AS tick, CAST(temperature + 0.5 AS DOUBLE) AS temperature FROM telemetry WHERE tick < {Generations})";

    /// <summary>Materializes the complete ordinary recursive telemetry series.</summary>
    /// <returns>All generated readings.</returns>
    [Benchmark(Baseline = true)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>[]> Ordinary() =>
        Snapshot.QuerySql($"WITH RECURSIVE telemetry AS {Body} SELECT sensor, tick, temperature FROM telemetry", CancellationToken.None).ToArrayAsync();

    /// <summary>Materializes the latest reading for each keyed sensor.</summary>
    /// <returns>Final sensor readings.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>[]> Keyed() =>
        Snapshot.QuerySql($"WITH RECURSIVE telemetry USING KEY (sensor) AS {Body} SELECT sensor, tick, temperature FROM telemetry", CancellationToken.None).ToArrayAsync();
}
