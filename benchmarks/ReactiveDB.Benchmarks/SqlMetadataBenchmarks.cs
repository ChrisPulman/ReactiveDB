// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures discovery with 100 four-column tables and no stored data.</summary>
[System.Diagnostics.DebuggerDisplay("Metadata benchmarks")]
[MemoryDiagnoser]
public class SqlMetadataBenchmarks
{
    /// <summary>Stable snapshot for every operation.</summary>
    private readonly Database _database = new();

    /// <summary>Creates a representative catalog once.</summary>
    /// <returns>Setup task.</returns>
    [GlobalSetup]
    public async Task SetupAsync()
    {
        const int count = 100;
        for (var index = 0; index < count; index++)
        {
            var sql = $"CREATE TABLE item{index} (id INTEGER PRIMARY KEY, label TEXT NOT NULL, price DECIMAL(12,2), created TIMESTAMP)";
            _ = await _database.ExecuteSqlAsync(sql, CancellationToken.None).ConfigureAwait(false);
        }
    }

    /// <summary>Projects one table's columns from the catalog.</summary>
    /// <returns>Rows in column order.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>[]> FilteredColumns() =>
        _database.Current.QuerySql("SELECT column_name, data_type FROM information_schema.columns WHERE table_name = 'item42' ORDER BY ordinal_position", CancellationToken.None).ToArrayAsync();

    /// <summary>Projects the names of every user table.</summary>
    /// <returns>All table names.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>[]> TableNames() =>
        _database.Current.QuerySql("SELECT table_name FROM information_schema.tables ORDER BY table_name", CancellationToken.None).ToArrayAsync();

    /// <summary>Reads a table's schema directly.</summary>
    /// <returns>Column metadata.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>[]> TableInfo() =>
        _database.Current.QuerySql("PRAGMA table_info('item42')", CancellationToken.None).ToArrayAsync();
}
