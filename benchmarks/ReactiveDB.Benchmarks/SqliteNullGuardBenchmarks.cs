// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using BenchmarkDotNet.Attributes;
using ReactiveDB.Tests;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures the cost of checking a SQLite partial predicate on the same unique key.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("SQLite index guard binding")]
public class SqliteNullGuardBenchmarks
{
    /// <summary>Source index with both key guards.</summary>
    private SqliteSchemaEntry _guarded = null!;

    /// <summary>Equivalent unfiltered key.</summary>
    private SqliteSchemaEntry _plain = null!;

    /// <summary>Actual column declarations.</summary>
    private SqliteTableInfo _table = null!;

    /// <summary>Extracts the index and table definitions before timing the parser.</summary>
    /// <returns>Verification completion.</returns>
    /// <exception cref="InvalidOperationException">A definition does not bind.</exception>
    [GlobalSetup]
    public async Task SetupAsync()
    {
        await using var stream = new MemoryStream(SqliteNullGuardFixture.Data(), false);
        await using var source = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        await foreach (var entry in source.ReadSchemaAsync(CancellationToken.None))
        {
            if (entry.Name == "samples")
            {
                _table = SqliteTableInfo.Parse(entry.Sql!);
            }
            else if (entry.Name == "by_sample")
            {
                _guarded = entry;
            }
        }

        var sql = _guarded.Sql!;
        _plain = _guarded with { Sql = sql[..sql.IndexOf(" WHERE ", StringComparison.Ordinal)] };
        if (!DirectKey() || !GuardedKey())
        {
            throw new InvalidOperationException("Expected both unique key definitions to bind.");
        }
    }

    /// <summary>Parses the unfiltered key.</summary>
    /// <returns>Whether both source columns bind.</returns>
    [Benchmark(Baseline = true)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool DirectKey() => SqliteImportIndex.TryRead(_plain, out _, out _, tableInfo: _table);

    /// <summary>Parses the key with a compound non-null predicate.</summary>
    /// <returns>Whether the predicate and both source columns bind.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool GuardedKey() => SqliteImportIndex.TryRead(_guarded, out _, out _, tableInfo: _table);
}
