// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares ordinary writes with uncontended and stale retry-enabled writes.</summary>
[MemoryDiagnoser]
[DebuggerDisplay("In-memory write retry")]
public class WriteRetryBenchmarks
{
    /// <summary>Maximum attempts allowed for the retry case.</summary>
    private const int MaximumAttempts = 2;

    /// <summary>Time bound for completing a retry-enabled write.</summary>
    private static readonly DatabaseWriteRetryOptions Options = new(MaximumAttempts, TimeSpan.Zero, TimeSpan.FromSeconds(30));

    /// <summary>Database reused across measurements.</summary>
    private Database _database = null!;

    /// <summary>Cached callback that forces the first attempt stale.</summary>
    private Func<DatabaseTransaction, DatabaseWriteAttempt, CancellationToken, ValueTask> _conflict = null!;

    /// <summary>Prepares callbacks and validates the version changes of each scenario.</summary>
    /// <returns>Setup completion.</returns>
    /// <exception cref="InvalidOperationException">A scenario did not publish the expected versions.</exception>
    [GlobalSetup]
    public async Task SetupAsync()
    {
        _database = new();
        _conflict = ForceConflictAsync;
        var before = _database.Current.Version;
        var ordinary = await OrdinaryAsync();
        var uncontended = await UncontendedAsync();
        var retry = await StaleRetryAsync();
        if (ordinary != before + 1 || uncontended != ordinary + 1 || retry != uncontended + MaximumAttempts
            || _database.Current.Version != retry)
        {
            throw new InvalidOperationException("Unexpected write retry benchmark versions.");
        }
    }

    /// <summary>Commits an ordinary empty transaction.</summary>
    /// <returns>Published version.</returns>
    [Benchmark(Baseline = true)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> OrdinaryAsync() => _database.WriteAsync(static (_, _) => ValueTask.CompletedTask, CancellationToken.None);

    /// <summary>Commits an empty retry-enabled transaction without contention.</summary>
    /// <returns>Published version.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> UncontendedAsync() =>
        _database.WriteWithRetryAsync(static (_, _, _) => ValueTask.CompletedTask, Options, CancellationToken.None);

    /// <summary>Retries an empty transaction after one deterministic stale conflict.</summary>
    /// <returns>Published version.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> StaleRetryAsync() => _database.WriteWithRetryAsync(_conflict, Options, CancellationToken.None);

    /// <summary>Publishes a competing empty transaction during the first attempt.</summary>
    /// <param name="transaction">Current transaction.</param>
    /// <param name="attempt">One-based attempt context.</param>
    /// <param name="token">Write cancellation.</param>
    /// <returns>Callback completion.</returns>
    private async ValueTask ForceConflictAsync(DatabaseTransaction transaction, DatabaseWriteAttempt attempt, CancellationToken token)
    {
        if (attempt.Number == 1)
        {
            _ = await _database.WriteAsync(static (_, _) => ValueTask.CompletedTask, token).ConfigureAwait(false);
        }
    }
}
