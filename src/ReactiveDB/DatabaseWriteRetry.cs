// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB;

/// <summary>Owns a single opt-in replay sequence. Only conflicts created by this sequence are retryable.</summary>
[System.Diagnostics.DebuggerDisplay("Attempt = {_attempt.Number}")]
internal sealed class DatabaseWriteRetry
{
    /// <summary>Identities do not extend database lifetime or expose file paths.</summary>
    private static readonly ConditionalWeakTable<object, Identity> Identities = new();

    /// <summary>Database handle identity.</summary>
    private readonly Guid _databaseId;

    /// <summary>Explicitly replayable callback.</summary>
    private readonly Func<DatabaseTransaction, DatabaseWriteAttempt, CancellationToken, ValueTask> _write;

    /// <summary>Metadata for the current publication attempt.</summary>
    private DatabaseWriteAttempt _attempt;

    /// <summary>Diagnostics from the attempt whose callback may be replayed.</summary>
    private List<SqlRejectQuery>? _copyRejects;

    /// <summary>Initializes a new instance of the <see cref="DatabaseWriteRetry"/> class.</summary>
    /// <param name="database">Owning database handle.</param>
    /// <param name="write">Replayable work.</param>
    private DatabaseWriteRetry(object database, Func<DatabaseTransaction, DatabaseWriteAttempt, CancellationToken, ValueTask> write)
    {
        _databaseId = Identities.GetValue(database, static _ => new Identity()).Id;
        _write = write;
    }

    /// <summary>Gets whether the returned version belongs to a competing writer.</summary>
    internal bool Conflicted { get; private set; }

    /// <summary>Executes attempts under one caller-linked cancellation budget.</summary>
    /// <param name="database">Owning handle.</param>
    /// <param name="execute">One complete staging and publication operation.</param>
    /// <param name="write">Work that accepts replay.</param>
    /// <param name="options">Attempt and time limits.</param>
    /// <param name="cancellationToken">Caller cancellation.</param>
    /// <returns>Committed version.</returns>
    /// <exception cref="DatabaseWriteConflictException">Every permitted attempt lost publication.</exception>
    internal static async ValueTask<long> ExecuteAsync(
        object database,
        Func<DatabaseWriteRetry, CancellationToken, ValueTask<long>> execute,
        Func<DatabaseTransaction, DatabaseWriteAttempt, CancellationToken, ValueTask> write,
        DatabaseWriteRetryOptions options,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(write);
        ArgumentNullException.ThrowIfNull(options);
        cancellationToken.ThrowIfCancellationRequested();
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(options.Timeout);
        var token = deadline.Token;
        var retry = new DatabaseWriteRetry(database, write);
        try
        {
            while (true)
            {
                token.ThrowIfCancellationRequested();
                var version = await execute(retry, token).ConfigureAwait(false);
                if (!retry.Conflicted)
                {
                    return version;
                }

                if (retry._attempt.Number == options.MaximumAttempts)
                {
                    throw new DatabaseWriteConflictException(retry._attempt, version);
                }

                if (options.Delay > TimeSpan.Zero)
                {
                    await Task.Delay(options.Delay, token).ConfigureAwait(false);
                }
            }
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested && token.IsCancellationRequested)
        {
            var current = database is DatabaseFile file ? file.Current : ((Database)database).Current;
            current.RandomState.ActiveLog?.TimedOut(new(), SqlDiagnosticLog.TransactionComponent);
            throw;
        }
    }

    /// <summary>Captures the actual basis selected by the writer before staging.</summary>
    /// <param name="version">Snapshot version.</param>
    internal void Begin(long version)
    {
        Conflicted = false;
        _attempt = new(_databaseId, Guid.NewGuid(), _attempt.Number + 1, version);
    }

    /// <summary>Invokes the callback once with the current attempt metadata.</summary>
    /// <param name="transaction">Fresh transaction.</param>
    /// <param name="cancellationToken">Shared deadline and caller token.</param>
    /// <returns>Staging completion.</returns>
    internal async ValueTask WriteAsync(DatabaseTransaction transaction, CancellationToken cancellationToken)
    {
        if (_copyRejects is not null)
        {
            foreach (var query in _copyRejects)
            {
                query.Discard();
            }
        }

        await _write(transaction, _attempt, cancellationToken).ConfigureAwait(false);
        _copyRejects = transaction.CopyRejects;
    }

    /// <summary>Marks a stale publication without allocating an exception on a recoverable conflict.</summary>
    /// <param name="latestVersion">Committed version observed at publication.</param>
    /// <returns>The competing writer's version for the retry coordinator.</returns>
    internal long Conflict(long latestVersion)
    {
        Conflicted = true;
        return latestVersion;
    }

    /// <summary>Opaque identity shared by all retry operations on a handle.</summary>
    private sealed class Identity
    {
        /// <summary>Gets the opaque identifier.</summary>
        internal Guid Id { get; } = Guid.NewGuid();
    }
}
