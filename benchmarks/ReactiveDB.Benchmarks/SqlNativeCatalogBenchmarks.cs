// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures filtered table metadata and schema discovery in a populated catalog.</summary>
[System.Diagnostics.DebuggerDisplay("Native catalog benchmarks")]
[MemoryDiagnoser]
public class SqlNativeCatalogBenchmarks
{
    /// <summary>Number of user tables in the catalog.</summary>
    private const int TableCount = 100;

    /// <summary>Number of built-in and user schemas.</summary>
    private const int SchemaCount = 5;

    /// <summary>Stable snapshot for each query.</summary>
    private readonly Database _database = new();

    /// <summary>Creates the catalog and verifies the queries return the expected rows.</summary>
    /// <returns>Setup task.</returns>
    /// <exception cref="InvalidOperationException">A catalog query returns an unexpected number of rows.</exception>
    [GlobalSetup]
    public async Task SetupAsync()
    {
        _ = await _database.ExecuteSqlAsync("CREATE SCHEMA reporting", CancellationToken.None).ConfigureAwait(false);
        _ = await _database.ExecuteSqlAsync("CREATE SCHEMA archive", CancellationToken.None).ConfigureAwait(false);
        for (var index = 0; index < TableCount; index++)
        {
            _ = await _database.ExecuteSqlAsync($"CREATE TABLE item{index} (id INTEGER PRIMARY KEY, label TEXT)", CancellationToken.None).ConfigureAwait(false);
        }

        if ((await InformationSchemaTableAsync().ConfigureAwait(false)).Length != 1
            || (await NativeTableAsync().ConfigureAwait(false)).Length != 1
            || (await SchemasAsync().ConfigureAwait(false)).Length != SchemaCount)
        {
            throw new InvalidOperationException("Unexpected catalog benchmark result count.");
        }
    }

    /// <summary>Finds a table through the information schema.</summary>
    /// <returns>Matching table names.</returns>
    [Benchmark(Baseline = true)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>[]> InformationSchemaTableAsync() =>
        _database.Current.QuerySql("SELECT table_name FROM information_schema.tables WHERE table_name = 'item42'", CancellationToken.None).ToArrayAsync();

    /// <summary>Finds the same table through the native catalog.</summary>
    /// <returns>Matching table names.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>[]> NativeTableAsync() =>
        _database.Current.QuerySql("SELECT table_name FROM reactivedb_tables() WHERE table_name = 'item42'", CancellationToken.None).ToArrayAsync();

    /// <summary>Enumerates schema names through the native catalog.</summary>
    /// <returns>Schema names.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>[]> SchemasAsync() =>
        _database.Current.QuerySql("SELECT schema_name FROM reactivedb_schemas()", CancellationToken.None).ToArrayAsync();
}
