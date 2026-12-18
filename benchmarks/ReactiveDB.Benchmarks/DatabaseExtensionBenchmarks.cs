// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures explicitly activated spatial queries in a database scope.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Version = {_database.Current.Version}")]
public class DatabaseExtensionBenchmarks
{
    /// <summary>Owns the activated database.</summary>
    private readonly Database _database = new();

    /// <summary>Activates spatial bindings before measuring result materialization.</summary>
    /// <returns>Setup completion.</returns>
    [GlobalSetup]
    public async Task Setup() => _ = await _database.ExecuteSqlAsync("INSTALL AND LOAD spatial", CancellationToken.None);

    /// <summary>Materializes spatial scalar results across generated rows.</summary>
    /// <returns>The actual spatial result rows.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task<IReadOnlyDictionary<string, object?>[]> Values() =>
        _database.Current.QuerySql("SELECT ST_X(ST_Point(i, i+1)) AS x FROM range(1024) r(i)", CancellationToken.None).ToArrayAsync().AsTask();
}
