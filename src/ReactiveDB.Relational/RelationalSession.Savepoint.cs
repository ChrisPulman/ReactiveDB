// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data.Common;
using System.Globalization;
using System.Runtime.ExceptionServices;

namespace ReactiveDB;

/// <summary>Executes commands inside an owned provider scope.</summary>
public sealed partial class RelationalSession
{
    /// <summary>Unique suffix for generated savepoint names.</summary>
    private static long _sequence;

    /// <summary>Owner of the transaction-wide commit decision.</summary>
    private readonly RelationalSession _root;

    /// <summary>Child currently executing user code, protected by the parent gate.</summary>
    private RelationalSession? _child;

    /// <summary>Prevents commit after a failed provider operation or scope cleanup.</summary>
    private volatile bool _rollbackOnly;

    /// <summary>Initializes a new instance of the <see cref="RelationalSession"/> class.</summary>
    /// <param name="parent">Exclusive parent scope.</param>
    private RelationalSession(RelationalSession parent)
        : this(parent._connection, parent._transaction) => _root = parent._root;

    /// <summary>Gets the adapter fallback for drivers with incomplete savepoint metadata.</summary>
    internal RelationalDialect? SavepointDialect { get; init; }

    /// <summary>Runs a nested unit of work in the current provider transaction.</summary>
    /// <param name="action">Use only the supplied child session until this callback completes.</param>
    /// <param name="cancellationToken">Cancels creation and user work. Recovery is uncancellable.</param>
    /// <returns>Completion after releasing the savepoint.</returns>
    /// <exception cref="InvalidOperationException">No transaction, expired scope or overlapping operation.</exception>
    /// <exception cref="NotSupportedException">The provider does not support savepoints.</exception>
    /// <exception cref="AggregateException">Work and recovery both failed.</exception>
    public async Task SavepointAsync(Func<RelationalSession, CancellationToken, Task> action, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(action);
        cancellationToken.ThrowIfCancellationRequested();
        ExceptionDispatchInfo? failure;
        Enter();
        try
        {
            var transaction = _transaction ?? throw new InvalidOperationException("Savepoints require a transaction.");
            if (!transaction.SupportsSavepoints && _root.SavepointDialect is null)
            {
                throw new NotSupportedException("The provider does not support savepoints.");
            }

            failure = await RunSavepointAsync(transaction, action, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            Exit();
        }

        failure?.Throw();
    }

    /// <summary>Invalidates an abandoned child and drains provider calls without waiting for user code.</summary>
    /// <param name="child">Abandoned session.</param>
    /// <returns>False to force transaction rollback.</returns>
    private static async ValueTask<bool> CloseChildAsync(RelationalSession child)
    {
        _ = await child.CloseAsync().ConfigureAwait(false);
        return false;
    }

    /// <summary>Separates recoverable callback errors from transaction-wide provider failures.</summary>
    /// <param name="transaction">Owning transaction.</param>
    /// <param name="action">Child callback.</param>
    /// <param name="token">User cancellation.</param>
    /// <returns>Original failure after successful restoration, if any.</returns>
    /// <exception cref="AggregateException">Work and cleanup both failed.</exception>
    private async Task<ExceptionDispatchInfo?> RunSavepointAsync(DbTransaction transaction, Func<RelationalSession, CancellationToken, Task> action, CancellationToken token)
    {
        var name = string.Create(CultureInfo.InvariantCulture, $"rdb_{Interlocked.Increment(ref _sequence):x}");
        ExceptionDispatchInfo? failure = null;
        try
        {
            if (_root.SavepointDialect == RelationalDialect.SqlServer && !transaction.SupportsSavepoints)
            {
                await SqlServerSavepointAsync(transaction, name, false, token).ConfigureAwait(false);
                failure = await InvokeChildAsync(action, token).ConfigureAwait(false);
                if (failure is not null)
                {
                    await SqlServerSavepointAsync(transaction, name, true, CancellationToken.None).ConfigureAwait(false);
                }

                return failure;
            }

            await transaction.SaveAsync(name, token).ConfigureAwait(false);
            failure = await InvokeChildAsync(action, token).ConfigureAwait(false);
            if (failure is not null)
            {
                await transaction.RollbackAsync(name, CancellationToken.None).ConfigureAwait(false);
            }

            await transaction.ReleaseAsync(name, CancellationToken.None).ConfigureAwait(false);
            return failure;
        }
        catch (Exception error)
        {
            _root._rollbackOnly = true;
            if (failure is not null)
            {
                throw new AggregateException("Savepoint work and recovery failed.", failure.SourceException, error);
            }

            throw;
        }
    }

    /// <summary>Uses SQL Server's named transaction commands. No release command is required.</summary>
    /// <param name="transaction">Enclosing transaction.</param>
    /// <param name="name">Generated savepoint identifier.</param>
    /// <param name="rollback">Whether to undo the child work.</param>
    /// <param name="token">Command cancellation.</param>
    /// <returns>Command completion.</returns>
    private async Task SqlServerSavepointAsync(DbTransaction transaction, string name, bool rollback, CancellationToken token)
    {
        await using var command = _connection.CreateCommand();
        command.Transaction = transaction;
        if (rollback)
        {
            command.CommandText = "ROLLBACK TRANSACTION @point";
        }
        else
        {
            command.CommandText = "SAVE TRANSACTION @point";
        }

        var parameter = command.CreateParameter();
        parameter.ParameterName = "@point";
        parameter.Value = name;
        _ = command.Parameters.Add(parameter);
        _ = await command.ExecuteNonQueryAsync(token).ConfigureAwait(false);
    }

    /// <summary>Transfers the active operation slot to a child during the callback.</summary>
    /// <param name="action">Child callback.</param>
    /// <param name="token">User cancellation.</param>
    /// <returns>Any error to restore before rethrowing.</returns>
    /// <exception cref="AggregateException">Work and cleanup both failed.</exception>
    private async Task<ExceptionDispatchInfo?> InvokeChildAsync(Func<RelationalSession, CancellationToken, Task> action, CancellationToken token)
    {
        var child = new RelationalSession(this);
        SetChild(child);

        ExceptionDispatchInfo? failure = null;
        try
        {
            await action(child, token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
        }
        catch (Exception error)
        {
            failure = ExceptionDispatchInfo.Capture(error);
        }

        SetChild(null);

        try
        {
            if (!await child.CloseAsync().ConfigureAwait(false))
            {
                failure ??= ExceptionDispatchInfo.Capture(new InvalidOperationException("Finish child operations before leaving a savepoint."));
            }
        }
        catch (Exception cleanup) when (failure is not null)
        {
            throw new AggregateException("Savepoint work and cleanup failed.", failure.SourceException, cleanup);
        }

        return failure;
    }

    /// <summary>Hands control between the provider and a child callback without racing scope closure.</summary>
    /// <param name="child">The child starting user work, or null when resuming provider work.</param>
    /// <exception cref="InvalidOperationException">The enclosing scope has already taken over cleanup.</exception>
    private void SetChild(RelationalSession? child)
    {
        lock (_gate)
        {
            if (_invalid)
            {
                throw new InvalidOperationException("The enclosing transaction ended during savepoint execution.");
            }

            _yielded = child is not null;
            _child = child;
        }
    }
}
