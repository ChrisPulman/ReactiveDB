// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures indexed parent and child mutations as the child population grows.</summary>
[System.Diagnostics.DebuggerDisplay("Foreign key benchmarks")]
[MemoryDiagnoser]
public class SqlForeignBenchmarks
{
    /// <summary>Small child population.</summary>
    private const int Small = 1000;

    /// <summary>Large child population.</summary>
    private const int Large = 100_000;

    /// <summary>Catalog shared across iterations.</summary>
    private readonly Database _database = new();

    /// <summary>Gets or sets the number of referencing rows.</summary>
    [Params(Small, Large)]
    public int Children { get; set; }

    /// <summary>Initializes two parents and a populated reverse index.</summary>
    /// <returns>Setup task.</returns>
    [GlobalSetup]
    public async Task SetupAsync()
    {
        var token = CancellationToken.None;
        _ = await _database.ExecuteSqlAsync("CREATE TABLE p (id INT PRIMARY KEY, n INT)", token).ConfigureAwait(false);
        _ = await _database.ExecuteSqlAsync("INSERT INTO p VALUES (1,0),(2,0)", token).ConfigureAwait(false);
        _ = await _database.ExecuteSqlAsync("CREATE TABLE c (id BIGINT PRIMARY KEY, pid INT REFERENCES p)", token).ConfigureAwait(false);
        _ = await _database.ExecuteSqlAsync($"INSERT INTO c SELECT i, 1 FROM range({Children}) t(i)", token).ConfigureAwait(false);
    }

    /// <summary>Modifies a parent with many incoming references.</summary>
    /// <returns>Affected rows.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> ParentUpdate() => _database.ExecuteSqlAsync("UPDATE p SET n = n + 1 WHERE id = 1", CancellationToken.None);

    /// <summary>Moves one child between parents using a primary key lookup.</summary>
    /// <returns>Affected rows.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> MoveChild() =>
        _database.ExecuteSqlAsync("INSERT INTO c VALUES (0, 1) ON CONFLICT DO UPDATE SET pid = 3 - pid", CancellationToken.None);
}
