// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures materialized spatial projection with captured activation bindings.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Spatial projection, snapshot = {_snapshot.Version}")]
public class StatementActivationBenchmarks
{
    /// <summary>Static engine contract version.</summary>
    private const string Version = "1.0.0";

    /// <summary>Database snapshot sharing its activated extension lifetime.</summary>
    private DatabaseSnapshot _snapshot = null!;

    /// <summary>Creates the isolated activated snapshot.</summary>
    /// <returns>Setup completion.</returns>
    [GlobalSetup]
    public async Task Setup()
    {
        var descriptor = new StaticExtensionDescriptor<object, SqlStatementBindings>("spatial", Version, (Version, Version), [], [], ([], [], []), static _ => new());
        var dispatcher = new StaticExtensionCommandDispatcher<object, SqlStatementBindings>(
            new([descriptor]),
            Version,
            static (entry, _) => ValueTask.FromResult(entry.Factory(new())),
            static _ => ValueTask.CompletedTask);
        _snapshot = new(0, ImmutableDictionary<string, ITableState>.Empty) { Extensions = new(dispatcher) };
        _ = await dispatcher.TryExecuteAsync("LOAD spatial", CancellationToken.None);
    }

    /// <summary>Releases the database extension lifetime.</summary>
    /// <returns>Cleanup completion.</returns>
    [GlobalCleanup]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask Cleanup() => _snapshot.Extensions!.Dispatcher.DisposeAsync();

    /// <summary>Materializes the computed coordinate rather than merely counting source rows.</summary>
    /// <returns>Materialized projection.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>[]> Project() =>
        _snapshot.QuerySql("WITH t AS (SELECT ST_Point(i, i+1) AS p FROM range(1024) t(i)) SELECT ST_X(p) AS x FROM t", CancellationToken.None).ToArrayAsync();
}
