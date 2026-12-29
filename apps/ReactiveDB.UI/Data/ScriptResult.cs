// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data;

/// <summary>Runs a complete script and keeps only its final result.</summary>
internal static class ScriptResult
{
    /// <summary>Runs a script through a channel that is closed afterwards. Rows of the last query stay readable.</summary>
    /// <param name="channel">Owned channel.</param>
    /// <param name="sql">Script.</param>
    /// <param name="cancellationToken">Stops the script and row reads.</param>
    /// <returns>The final rows, or the number of changed rows.</returns>
    /// <exception cref="InvalidOperationException">The script starts a transaction and does not end it.</exception>
    internal static async ValueTask<ExecutionResult> RunAsync(IQueryChannel channel, string sql, CancellationToken cancellationToken)
    {
        long affected = 0;
        ResultSet? rows = null;
        var count = 0;
        await using var owned = channel.ConfigureAwait(false);
        await foreach (var result in channel.ExecuteAsync(sql, ExecutionOptions.Everything, cancellationToken).ConfigureAwait(false))
        {
            rows = result.Rows;

            // A statement with RETURNING has rows and still changes some.
            affected += result.Affected;
            count++;
        }

        return channel.InTransaction
            ? throw new InvalidOperationException("The script started a transaction but did not end it, so its changes were undone. Add COMMIT at the end.")
            : new(rows, affected, count);
    }
}
