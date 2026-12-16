// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares a direct primary key lookup with the same query through a view.</summary>
[System.Diagnostics.DebuggerDisplay("SQL view benchmarks")]
[MemoryDiagnoser]
public class SqlViewBenchmarks
{
    /// <summary>Reusable populated catalog.</summary>
    private readonly Database _database = new();

    /// <summary>Populates the source and validates both query paths.</summary>
    /// <returns>Setup task.</returns>
    /// <exception cref="InvalidOperationException">The two queries did not return one row each.</exception>
    [GlobalSetup]
    public async Task SetupAsync()
    {
        var token = CancellationToken.None;
        _ = await _database.ExecuteSqlAsync("CREATE TABLE items (id BIGINT PRIMARY KEY, n BIGINT)", token).ConfigureAwait(false);
        _ = await _database.ExecuteSqlAsync("INSERT INTO items SELECT i, i + 1 FROM range(10000) t(i)", token).ConfigureAwait(false);
        _ = await _database.ExecuteSqlAsync("CREATE VIEW inventory AS SELECT * FROM items", token).ConfigureAwait(false);
        if (await Direct().ConfigureAwait(false) != 1 || await ThroughView().ConfigureAwait(false) != 1)
        {
            throw new InvalidOperationException("Unexpected view benchmark result.");
        }
    }

    /// <summary>Reads one row by its primary key.</summary>
    /// <returns>Match count.</returns>
    [Benchmark(Baseline = true)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<int> Direct() => _database.Current.QuerySql("SELECT n FROM items WHERE id = 5000", CancellationToken.None).CountAsync();

    /// <summary>Reads the same key through the stored definition.</summary>
    /// <returns>Match count.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<int> ThroughView() => _database.Current.QuerySql("SELECT n FROM inventory WHERE id = 5000", CancellationToken.None).CountAsync();
}
