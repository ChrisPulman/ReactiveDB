// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares catalog reads of two-column views with the same output declarations.</summary>
[System.Diagnostics.DebuggerDisplay("View metadata")]
[MemoryDiagnoser]
public class ViewMetadataBenchmarks
{
    /// <summary>Shared immutable catalog after setup.</summary>
    private readonly Database _database = new();

    /// <summary>Verifies both descriptions without evaluating the invalid cast.</summary>
    /// <returns>Setup completion.</returns>
    /// <exception cref="InvalidOperationException">The reported schema differs.</exception>
    [GlobalSetup]
    public async Task SetupAsync()
    {
        var token = CancellationToken.None;
        _ = await _database.ExecuteSqlAsync("CREATE TABLE readings (id INTEGER, value BIGINT)", token);
        _ = await _database.ExecuteSqlAsync("CREATE VIEW direct_view AS SELECT id, value FROM readings", token);
        _ = await _database.ExecuteSqlAsync("CREATE VIEW cast_view AS SELECT 1 AS id, CAST('bad' AS BIGINT) AS value", token);
        var direct = await DirectAsync();
        var computed = await ComputedAsync();
        const int width = 2;
        const string type = "column_type";
        if (direct.Length != width || computed.Length != width
            || direct[0][type] is not "INTEGER" || computed[0][type] is not "INTEGER"
            || direct[1][type] is not "BIGINT" || computed[1][type] is not "BIGINT")
        {
            throw new InvalidOperationException("Unexpected view schema.");
        }
    }

    /// <summary>Describes direct references.</summary>
    /// <returns>Catalog metadata.</returns>
    [Benchmark(Baseline = true)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>[]> DirectAsync() =>
        _database.Current.QuerySql("DESCRIBE direct_view", CancellationToken.None).ToArrayAsync();

    /// <summary>Describes literals and casts without materializing the view.</summary>
    /// <returns>Catalog metadata.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>[]> ComputedAsync() =>
        _database.Current.QuerySql("DESCRIBE cast_view", CancellationToken.None).ToArrayAsync();
}
