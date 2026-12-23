// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Runtime.CompilerServices;
using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares equal-sized dimension scans and structural length-based index generation.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("List dimensions, 128 output indices")]
public class ListDimensionsBenchmarks
{
    /// <summary>Number of scalar components and emitted indices in every workload.</summary>
    private const int ComponentCount = 128;

    /// <summary>Database holding prebuilt flat and nested lists.</summary>
    private Database _database = null!;

    /// <summary>Verifies the count and arithmetic-series checksum of emitted indices.</summary>
    /// <param name="rows">Materialized index rows.</param>
    /// <exception cref="InvalidOperationException">Output differs from the expected index series.</exception>
    public static void Verify(IReadOnlyDictionary<string, object?>[] rows)
    {
        long sum = 0;
        foreach (var row in rows)
        {
            sum += Convert.ToInt64(row["position"], CultureInfo.InvariantCulture);
        }

        const int divisor = 2;
        if (rows.Length != ComponentCount || sum != (long)ComponentCount * (ComponentCount + 1) / divisor)
        {
            throw new InvalidOperationException("Unexpected list dimension index output.");
        }
    }

    /// <summary>Creates lists with identical scalar component counts and checks every workload.</summary>
    /// <returns>Setup completion.</returns>
    [GlobalSetup]
    public async Task SetupAsync()
    {
        _database = new();
        _ = await _database.ExecuteSqlAsync($"CREATE TABLE flat AS SELECT range({ComponentCount}) AS items", CancellationToken.None);
        _ = await _database.ExecuteSqlAsync($"CREATE TABLE nested AS SELECT [range({ComponentCount})] AS items", CancellationToken.None);
        Verify(await OneDimension());
        Verify(await TwoDimensions());
        Verify(await StructuralLength());
    }

    /// <summary>Emits indices from a flat list containing 128 scalar components.</summary>
    /// <returns>Materialized indices.</returns>
    [Benchmark(Baseline = true)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>[]> OneDimension() =>
        _database.Current.QuerySql("SELECT generate_subscripts(items, 1) AS position FROM flat", CancellationToken.None).ToArrayAsync();

    /// <summary>Emits second-dimension indices from a nested list with the same scalar component count.</summary>
    /// <returns>Materialized indices.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>[]> TwoDimensions() =>
        _database.Current.QuerySql("SELECT generate_subscripts(items, 2) AS position FROM nested", CancellationToken.None).ToArrayAsync();

    /// <summary>Generates the equivalent index series using the first child's structural length.</summary>
    /// <returns>Materialized indices.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>[]> StructuralLength() =>
        _database.Current.QuerySql("SELECT unnest(range(1, array_length(items[1]) + 1)) AS position FROM nested", CancellationToken.None).ToArrayAsync();
}
