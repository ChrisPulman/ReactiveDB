// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using static ReactiveDB.SqlScriptSyntax;
using Writer = System.Func<ReactiveDB.DatabaseTransaction, System.Threading.CancellationToken, System.Threading.Tasks.ValueTask>;

namespace ReactiveDB;

/// <summary>Atomic SQL script execution.</summary>
public static class SqlBatchExtensions
{
    /// <summary>Extensions for an in-memory database.</summary>
    /// <param name="database">The target database.</param>
    extension(Database database)
    {
        /// <summary>Executes a script atomically.</summary>
        /// <param name="sql">The SQL script.</param>
        /// <param name="cancellationToken">Cancels staging or publication.</param>
        /// <returns>The affected row count.</returns>
        public ValueTask<long> ExecuteBatchAsync(string sql, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(database);
            return ExecuteAsync(database.WriteAsync, database.Current.Definitions, sql, cancellationToken);
        }
    }

    /// <summary>Extensions for a persistent database.</summary>
    /// <param name="database">The target database.</param>
    extension(DatabaseFile database)
    {
        /// <summary>Executes a script atomically.</summary>
        /// <param name="sql">The SQL script.</param>
        /// <param name="cancellationToken">Cancels staging or publication.</param>
        /// <returns>The affected row count.</returns>
        public ValueTask<long> ExecuteBatchAsync(string sql, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(database);
            return ExecuteAsync(database.WriteAsync, database.Current.Definitions, sql, cancellationToken);
        }
    }

    /// <summary>Stages the script and publishes only successful commits.</summary>
    /// <param name="write">The atomic writer.</param>
    /// <param name="definitions">Script catalog.</param>
    /// <param name="sql">The script.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>The affected count.</returns>
    private static async ValueTask<long> ExecuteAsync(Func<Writer, CancellationToken, ValueTask<long>> write, SqlDefinitions definitions, string sql, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(sql);
        token.ThrowIfCancellationRequested();
        var statements = Split(SqlComments.Normalize(SqlComments.Prepare(sql, token)));
        var originalCount = statements.Count;
        var rollback = Unframe(statements);
        var aborted = new OperationCanceledException("Explicit script rollback.");
        var ordinal = originalCount == statements.Count ? 0 : 1;
        long affected = 0;
        async ValueTask StageAsync(DatabaseTransaction transaction, CancellationToken cancellation)
        {
            var savepoints = new List<(string Name, DatabaseTransaction.Savepoint State, long Affected)>();
            foreach (var statement in statements)
            {
                ordinal++;
                cancellation.ThrowIfCancellationRequested();
                var (control, name) = GetTransactionControl(statement);
                if (control == TransactionControl.Save)
                {
                    savepoints.Add((name, transaction.CaptureSavepoint(), affected));
                }
                else if (control is TransactionControl.Restore or TransactionControl.Release)
                {
                    var index = FindSavepoint(savepoints, name);
                    if (control == TransactionControl.Restore)
                    {
                        transaction.RestoreSavepoint(savepoints[index].State);
                        affected = savepoints[index].Affected;
                        index++;
                    }

                    savepoints.RemoveRange(index, savepoints.Count - index);
                }
                else
                {
                    affected += await transaction.ExecuteSqlAsync(statement, cancellation).ConfigureAwait(false);
                }
            }

            if (rollback)
            {
                throw aborted;
            }
        }

        try
        {
            SqlScriptParser.ValidateBatch(statements, definitions, token, ref ordinal);
            _ = await write(StageAsync, token).ConfigureAwait(false);
        }
        catch (OperationCanceledException exception) when (ReferenceEquals(exception, aborted))
        {
            return 0;
        }
        catch (Exception error)
        {
            SqlDiagnostic.Rebase(error, sql, Math.Max(1, ordinal));
            throw;
        }

        return affected;
    }

    /// <summary>Validates and removes optional transaction framing.</summary>
    /// <param name="statements">Script statements.</param>
    /// <returns>Whether rollback was requested.</returns>
    /// <exception cref="ArgumentException">Framing is malformed or incomplete.</exception>
    private static bool Unframe(List<string> statements)
    {
        var framed = false;
        for (var i = 0; i < statements.Count; i++)
        {
            var (control, _) = GetTransactionControl(statements[i]);
            if (IsInterior(control, framed))
            {
                continue;
            }

            if (control == TransactionControl.Begin && i == 0)
            {
                framed = true;
                continue;
            }

            if (framed && i == statements.Count - 1 && control is TransactionControl.Commit or TransactionControl.Rollback)
            {
                statements.RemoveAt(i);
                statements.RemoveAt(0);
                return control == TransactionControl.Rollback;
            }

            throw new ArgumentException("Invalid transaction control: an opener must be first and COMMIT, ROLLBACK or ABORT must close the frame.", nameof(statements));
        }

        if (framed)
        {
            throw new ArgumentException("A framed script requires COMMIT, ROLLBACK or ABORT.", nameof(statements));
        }

        return false;
    }

    /// <summary>Checks which statements may appear within a frame.</summary>
    /// <param name="control">Statement kind.</param>
    /// <param name="framed">Whether the explicit transaction has begun.</param>
    /// <returns>Whether execution can continue within the batch.</returns>
    private static bool IsInterior(TransactionControl control, bool framed) =>
        control == TransactionControl.None || (framed && control is TransactionControl.Save or TransactionControl.Restore or TransactionControl.Release);
}
