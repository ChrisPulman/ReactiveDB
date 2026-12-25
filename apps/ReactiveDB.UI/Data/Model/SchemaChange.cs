// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data.Common;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Data.Model;

/// <summary>Applies reviewed schema changes.</summary>
internal static class SchemaChange
{
    /// <summary>Runs the statements of a change on one connection. When one fails, unfinished work is undone where the source can do that.</summary>
    /// <param name="session">Source.</param>
    /// <param name="steps">Statements.</param>
    /// <param name="cancellationToken">Stops the change.</param>
    /// <returns>Completion of the change.</returns>
    internal static async Task RunAsync(IDataSession session, IReadOnlyList<DesignStep> steps, CancellationToken cancellationToken)
    {
        var channel = session.OpenChannel();
        await using var owned = channel.ConfigureAwait(false);
        try
        {
            await RunAsync(channel, session.Dialect.Script(steps), cancellationToken).ConfigureAwait(false);
        }
        catch (Exception)
        {
            await RecoverAsync(channel, session.Dialect.Recovery).ConfigureAwait(false);
            throw;
        }
    }

    /// <summary>Runs a script and reads every result, because some sources only work while their rows are read.</summary>
    /// <param name="channel">Connection.</param>
    /// <param name="sql">Script.</param>
    /// <param name="cancellationToken">Stops the script.</param>
    /// <returns>Completion of the script.</returns>
    private static async Task RunAsync(IQueryChannel channel, string sql, CancellationToken cancellationToken)
    {
        await foreach (var result in channel.ExecuteAsync(sql, ExecutionOptions.Everything, cancellationToken).ConfigureAwait(false))
        {
            if (result.Rows is not { } rows)
            {
                continue;
            }

            await foreach (var row in rows.Rows.ConfigureAwait(false))
            {
                _ = row;
            }
        }
    }

    /// <summary>Returns a connection to its ordinary state after a failure.</summary>
    /// <param name="channel">Connection.</param>
    /// <param name="statements">Statements, of which some fail when there is nothing to undo.</param>
    /// <returns>Completion of the work.</returns>
    private static async Task RecoverAsync(IQueryChannel channel, IReadOnlyList<string> statements)
    {
        foreach (var statement in statements)
        {
            try
            {
                await RunAsync(channel, statement, CancellationToken.None).ConfigureAwait(false);
            }
            catch (Exception error) when (error is DbException or InvalidOperationException)
            {
                // The first failure explains the problem, and the connection is closed afterwards.
            }
        }
    }
}
