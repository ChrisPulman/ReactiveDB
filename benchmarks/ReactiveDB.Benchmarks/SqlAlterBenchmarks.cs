// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures metadata edits and physical column rewrites on two populations.</summary>
[System.Diagnostics.DebuggerDisplay("SQL schema benchmarks")]
[MemoryDiagnoser]
public class SqlAlterBenchmarks
{
    /// <summary>Small population.</summary>
    private const int Small = 100;

    /// <summary>Large population.</summary>
    private const int Large = 10_000;

    /// <summary>Data loaded before the timed operations.</summary>
    private readonly Database _database = new();

    /// <summary>Gets or sets the number of stored rows.</summary>
    [Params(Small, Large)]
    public int Rows { get; set; }

    /// <summary>Builds the starting catalog.</summary>
    /// <returns>Setup task.</returns>
    /// <exception cref="InvalidOperationException">Incorrect population.</exception>
    [GlobalSetup]
    public async Task SetupAsync()
    {
        var token = CancellationToken.None;
        _ = await _database.ExecuteSqlAsync("CREATE TABLE data (id BIGINT PRIMARY KEY, n BIGINT)", token).ConfigureAwait(false);
        var count = await _database.ExecuteSqlAsync($"INSERT INTO data SELECT i AS id, i AS n FROM range({Rows}) t(i)", token).ConfigureAwait(false);
        if (count != Rows)
        {
            throw new InvalidOperationException("Incorrect schema benchmark population.");
        }
    }

    /// <summary>Changes a default without copying stored values.</summary>
    /// <returns>Affected count.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> SetDefault() =>
        _database.ExecuteSqlAsync("ALTER TABLE data ALTER COLUMN n SET DEFAULT 1", CancellationToken.None);

    /// <summary>Evaluates a conversion on every stored row.</summary>
    /// <returns>Affected count.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> RewriteValues() =>
        _database.ExecuteSqlAsync("ALTER TABLE data ALTER COLUMN n TYPE BIGINT USING id", CancellationToken.None);
}
