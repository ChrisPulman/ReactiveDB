// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares identity and recursive child promotion for map set operations.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Structural map set promotion")]
public class StructuralMapBenchmarks
{
    /// <summary>Number of maps in each input relation.</summary>
    private const int RowCount = 256;

    /// <summary>Database containing inputs materialized before measurement.</summary>
    private Database _database = null!;

    /// <summary>Creates equivalent narrow and wide map inputs outside measurement.</summary>
    /// <returns>Setup completion.</returns>
    [GlobalSetup]
    public async Task SetupAsync()
    {
        _database = new();
        _ = await _database.ExecuteSqlAsync("CREATE TABLE narrow_maps (value MAP(INTEGER, INTEGER))", CancellationToken.None);
        _ = await _database.ExecuteSqlAsync("CREATE TABLE wide_maps (value MAP(BIGINT, DOUBLE))", CancellationToken.None);
        _ = await _database.ExecuteSqlAsync(
            $"INSERT INTO narrow_maps SELECT MAP([CAST(i AS INTEGER)], [CAST(i AS INTEGER)]) FROM range({RowCount}) t(i)",
            CancellationToken.None);
        _ = await _database.ExecuteSqlAsync(
            $"INSERT INTO wide_maps SELECT MAP([i], [CAST(i AS DOUBLE)]) FROM range({RowCount}) t(i)",
            CancellationToken.None);
    }

    /// <summary>Materializes a set union whose map declarations already agree.</summary>
    /// <returns>Distinct maps.</returns>
    [Benchmark(Baseline = true)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>[]> Identity() =>
        _database.Current.QuerySql("SELECT value FROM wide_maps UNION SELECT value FROM wide_maps", CancellationToken.None).ToArrayAsync();

    /// <summary>Materializes an equivalent union requiring key and value promotion.</summary>
    /// <returns>Distinct maps with the common wide declaration.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>[]> Promoted() =>
        _database.Current.QuerySql("SELECT value FROM narrow_maps UNION SELECT value FROM wide_maps", CancellationToken.None).ToArrayAsync();
}
