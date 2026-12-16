// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Updates 256 rows from a matching source using two equivalent predicates.</summary>
[System.Diagnostics.DebuggerDisplay("Joined updates")]
[MemoryDiagnoser]
public class SqlMutationJoinBenchmarks
{
    /// <summary>Update shared by both strategies.</summary>
    private const string Statement = "UPDATE items AS t SET amount = s.delta FROM changes AS s WHERE t.id = s.id";

    /// <summary>Database reused between updates.</summary>
    private readonly Database _database = new();

    /// <summary>Initializes both inputs outside the timed region.</summary>
    /// <returns>Setup task.</returns>
    [GlobalSetup]
    public async Task SetupAsync()
    {
        var token = CancellationToken.None;
        _ = await _database.ExecuteSqlAsync("CREATE TABLE items (id BIGINT PRIMARY KEY, amount BIGINT)", token).ConfigureAwait(false);
        _ = await _database.ExecuteSqlAsync("CREATE TABLE changes (id BIGINT, delta BIGINT)", token).ConfigureAwait(false);
        _ = await _database.ExecuteSqlAsync("INSERT INTO items SELECT i, i AS v FROM range(256) t(i)", token).ConfigureAwait(false);
        _ = await _database.ExecuteSqlAsync("INSERT INTO changes SELECT i, i AS v FROM range(256) t(i)", token).ConfigureAwait(false);
    }

    /// <summary>Forces the general predicate evaluator over nonnegative keys.</summary>
    /// <returns>Updated row count.</returns>
    [Benchmark(Baseline = true)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> Scan() => _database.ExecuteSqlAsync($"{Statement} AND s.id >= 0", CancellationToken.None);

    /// <summary>Indexes source rows by equality key.</summary>
    /// <returns>Updated row count.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> Equality() => _database.ExecuteSqlAsync(Statement, CancellationToken.None);
}
