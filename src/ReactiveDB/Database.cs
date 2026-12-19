// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using System.Runtime.CompilerServices;

namespace ReactiveDB;

/// <summary>Publishes atomic, in-memory transactions spanning multiple named tables.</summary>
[System.Diagnostics.DebuggerDisplay("Version = {Current.Version}")]
public sealed class Database : ISqlReturningExecutor
{
    /// <summary>All tables and their common commit sequence.</summary>
    private DatabaseSnapshot _current = new(0, ImmutableDictionary.Create<string, ITableState>(StringComparer.OrdinalIgnoreCase)) { Extensions = DatabaseExtensionFactory.Create() };

    /// <summary>Gets a consistent catalog for repeatable reads.</summary>
    public DatabaseSnapshot Current => Volatile.Read(ref _current);

    /// <inheritdoc/>
    public async ValueTask<IReadOnlyList<IReadOnlyDictionary<string, object?>>> ExecuteReturningAsync(string sql, CancellationToken cancellationToken)
    {
        var output = new List<IReadOnlyDictionary<string, object?>>();
        var command = new SqlCommand(sql, output);
        _ = await WriteAsync(command.StageAsync, cancellationToken).ConfigureAwait(false);
        return output;
    }

    /// <summary>Executes one SQL mutation or static extension command.</summary>
    /// <param name="sql">SQL statement.</param>
    /// <param name="cancellationToken">Cancels before publication.</param>
    /// <returns>The number of affected rows.</returns>
    public async ValueTask<long> ExecuteSqlAsync(string sql, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(sql);
        if (await Current.Extensions!.Dispatcher.TryExecuteAsync(sql, cancellationToken).ConfigureAwait(false))
        {
            return 0;
        }

        if (Current.TryApplySession(sql) || SqlStatistics.TryAnalyze(sql, Current, cancellationToken))
        {
            return 0;
        }

        var command = new SqlCommand(sql);
        _ = await WriteAsync(command.StageAsync, cancellationToken).ConfigureAwait(false);
        return command.Affected;
    }

    /// <summary>Executes a callback once. Failure, cancellation or a stale base aborts the entire transaction.</summary>
    /// <param name="write">Operations to stage and await before publication.</param>
    /// <param name="cancellationToken">Cancels before publication.</param>
    /// <returns>The committed version.</returns>
    /// <exception cref="InvalidOperationException">A concurrent transaction committed first.</exception>
    public async ValueTask<long> WriteAsync(Func<DatabaseTransaction, CancellationToken, ValueTask> write, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(write);
        cancellationToken.ThrowIfCancellationRequested();
        var before = Current;
        var transaction = new DatabaseTransaction(before, false);
        await write(transaction, cancellationToken).ConfigureAwait(false);
        var after = transaction.Freeze();
        cancellationToken.ThrowIfCancellationRequested();
        if (!ReferenceEquals(before, Interlocked.CompareExchange(ref _current, after, before)))
        {
            throw new InvalidOperationException("Transaction conflict. A newer catalog version has committed.");
        }

        before.Changed.SetResult();
        return after.Version;
    }

    /// <summary>Yields the latest consistent catalog, coalescing updates for slow consumers.</summary>
    /// <param name="cancellationToken">Cancels observation.</param>
    /// <returns>Initial and subsequent database snapshots.</returns>
    public async IAsyncEnumerable<DatabaseSnapshot> WatchAsync([EnumeratorCancellation] CancellationToken cancellationToken)
    {
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var snapshot = Current;
            yield return snapshot;
            await snapshot.Changed.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
    }
}
