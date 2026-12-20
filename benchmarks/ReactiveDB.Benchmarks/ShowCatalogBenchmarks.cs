// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures catalog discovery with tables and views.</summary>
[System.Diagnostics.DebuggerDisplay("SHOW catalog benchmarks")]
[MemoryDiagnoser]
public class ShowCatalogBenchmarks
{
    /// <summary>Stable snapshot for every operation.</summary>
    private readonly Database _database = new();

    /// <summary>Creates a mixed catalog once.</summary>
    /// <returns>Setup task.</returns>
    [GlobalSetup]
    public async Task SetupAsync()
    {
        const int count = 100;
        for (var index = 0; index < count; index++)
        {
            _ = await _database.ExecuteSqlAsync($"CREATE TABLE item{index} (id INTEGER PRIMARY KEY, label TEXT, price DECIMAL(12,2))", CancellationToken.None).ConfigureAwait(false);
            _ = await _database.ExecuteSqlAsync($"CREATE VIEW view{index} AS SELECT id, label FROM item{index}", CancellationToken.None).ConfigureAwait(false);
        }
    }

    /// <summary>Lists available database names.</summary>
    /// <returns>Database metadata rows.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>[]> Databases() =>
        _database.Current.QuerySql("SHOW DATABASES", CancellationToken.None).ToArrayAsync();

    /// <summary>Lists tables and views with column metadata.</summary>
    /// <returns>Catalog metadata rows.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>[]> AllTables() =>
        _database.Current.QuerySql("SHOW ALL TABLES", CancellationToken.None).ToArrayAsync();

    /// <summary>Lists names through quoted catalog and schema components.</summary>
    /// <returns>Scoped relation names.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>[]> QuotedScope() =>
        _database.Current.QuerySql("SHOW TABLES FROM \"ReactiveDB\" . \"MAIN\"", CancellationToken.None).ToArrayAsync();
}
