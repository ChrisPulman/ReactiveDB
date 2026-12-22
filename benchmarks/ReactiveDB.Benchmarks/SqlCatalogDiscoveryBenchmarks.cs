// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares ordinary and expanded catalog discovery for identical main tables.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Catalog discovery over 128 main tables")]
public class SqlCatalogDiscoveryBenchmarks
{
    /// <summary>Number of relations in the test catalog.</summary>
    private const int TableCount = 128;

    /// <summary>Database populated outside measurement.</summary>
    private readonly Database _database = new();

    /// <summary>Creates ordinary main tables and verifies both discovery results.</summary>
    /// <returns>Setup completion.</returns>
    /// <exception cref="InvalidOperationException">Discovery results differ from the created tables.</exception>
    [GlobalSetup]
    public async Task SetupAsync()
    {
        for (var index = 0; index < TableCount; index++)
        {
            _ = await _database.ExecuteSqlAsync($"CREATE TABLE catalog_table_{index} (id INTEGER)", CancellationToken.None).ConfigureAwait(false);
        }

        var ordinary = await _database.Current.QuerySql("SELECT name FROM pragma_show_tables()", CancellationToken.None).ToArrayAsync().ConfigureAwait(false);
        var expanded = await _database.Current.QuerySql("SELECT name FROM pragma_show_tables_expanded()", CancellationToken.None).ToArrayAsync().ConfigureAwait(false);
        if (ordinary.Length != TableCount || expanded.Length != TableCount)
        {
            throw new InvalidOperationException("Catalog discovery must return all main tables.");
        }

        for (var index = 0; index < TableCount; index++)
        {
            if (!Equals(ordinary[index]["name"], expanded[index]["name"]))
            {
                throw new InvalidOperationException("Catalog discovery returned different table names.");
            }
        }
    }

    /// <summary>Materializes names through ordinary catalog discovery.</summary>
    /// <returns>Discovered table rows.</returns>
    [Benchmark(Baseline = true)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>[]> Ordinary() => _database.Current.QuerySql(
        "SELECT name FROM pragma_show_tables()",
        CancellationToken.None).ToArrayAsync();

    /// <summary>Materializes the same names through expanded catalog discovery.</summary>
    /// <returns>Discovered table rows.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>[]> Expanded() => _database.Current.QuerySql(
        "SELECT name FROM pragma_show_tables_expanded()",
        CancellationToken.None).ToArrayAsync();
}
