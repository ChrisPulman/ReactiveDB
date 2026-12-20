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

    /// <summary>Common merge input and match key.</summary>
    private const string Merge = "MERGE INTO items AS t USING changes AS s ON t.id = s.id";

    /// <summary>Merge action for both predicates.</summary>
    private const string Action = " WHEN MATCHED THEN UPDATE SET amount = s.delta";

    /// <summary>One input for both CTE modes.</summary>
    private const string Input = "(SELECT id, delta FROM changes)";

    /// <summary>Repeated lookup and membership test on the same source.</summary>
    private const string Lookup = "UPDATE items t SET amount = (SELECT delta FROM src s WHERE s.id = t.id) WHERE t.id IN (SELECT id FROM src)";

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

    /// <summary>Runs the merge scan with one redundant condition.</summary>
    /// <returns>Updated row count.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> MergeScan() => _database.ExecuteSqlAsync($"{Merge} AND s.id >= 0{Action}", CancellationToken.None);

    /// <summary>Runs an indexed merge over the same inputs.</summary>
    /// <returns>Updated row count.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> MergeEquality() => _database.ExecuteSqlAsync($"{Merge}{Action}", CancellationToken.None);

    /// <summary>Matches reordered source columns by name for a shorthand update.</summary>
    /// <returns>Updated row count.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> MergeShorthandNames() => _database.ExecuteSqlAsync(
        "MERGE INTO items t USING (SELECT delta AS amount, id FROM changes) s ON t.id = s.id WHEN MATCHED THEN UPDATE",
        CancellationToken.None);

    /// <summary>Aligns the same update by explicit source positions.</summary>
    /// <returns>Updated row count.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> MergeShorthandPositions() => _database.ExecuteSqlAsync(
        "MERGE INTO items t USING changes s ON t.id = s.id WHEN MATCHED THEN UPDATE BY POSITION",
        CancellationToken.None);

    /// <summary>Reuses materialized source rows across two read sites.</summary>
    /// <returns>Updated row count.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> CteCached() => _database.ExecuteSqlAsync($"WITH src AS MATERIALIZED {Input} {Lookup}", CancellationToken.None);

    /// <summary>Reads the source twice using independent streaming scans.</summary>
    /// <returns>Updated row count.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> CteStreamed() => _database.ExecuteSqlAsync($"WITH src AS NOT MATERIALIZED {Input} {Lookup}", CancellationToken.None);

    /// <summary>Matches the same unique keys directly through a joined update.</summary>
    /// <returns>Updated row count.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> CteJoined() => _database.ExecuteSqlAsync($"WITH src AS {Input} UPDATE items t SET amount = s.delta FROM src s WHERE s.id = t.id", CancellationToken.None);

    /// <summary>Indexes source rows by equality key.</summary>
    /// <returns>Updated row count.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> Equality() => _database.ExecuteSqlAsync(Statement, CancellationToken.None);
}
