// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;

namespace ReactiveDB.UI.State.Design;

/// <summary>First rows of the last result of a script.</summary>
/// <param name="Columns">Column names.</param>
/// <param name="Rows">Values in column order.</param>
/// <param name="IsComplete">Whether these are all rows.</param>
/// <param name="Message">Message of the source, or an empty text.</param>
internal sealed record ScriptRows(string[] Columns, object?[][] Rows, bool IsComplete, string Message)
{
    /// <summary>Most rows that are kept.</summary>
    internal const int Limit = 1000;

    /// <summary>Runs a script and reads it to its end.</summary>
    /// <param name="session">Source.</param>
    /// <param name="sql">Script.</param>
    /// <param name="cancellationToken">Stops the script.</param>
    /// <returns>The rows.</returns>
    internal static async Task<ScriptRows> RunAsync(IDataSession session, string sql, CancellationToken cancellationToken)
    {
        var channel = session.OpenChannel();
        await using var owned = channel.ConfigureAwait(false);
        var last = new ScriptRows([], [], true, string.Empty);
        await foreach (var result in channel.ExecuteAsync(sql, new(Limit + 1), cancellationToken).ConfigureAwait(false))
        {
            var message = result.Message ?? last.Message;
            last = result.Rows is null ? last with { Message = message } : await ReadAsync(result.Rows, message, cancellationToken).ConfigureAwait(false);
        }

        return last;
    }

    /// <summary>Reads the first rows of a result.</summary>
    /// <param name="result">Result.</param>
    /// <param name="message">Message of the source.</param>
    /// <param name="cancellationToken">Stops the script.</param>
    /// <returns>The rows.</returns>
    private static async Task<ScriptRows> ReadAsync(ResultSet result, string message, CancellationToken cancellationToken)
    {
        var rows = new List<object?[]>();
        var isComplete = true;
        await foreach (var row in result.Rows.WithCancellation(cancellationToken).ConfigureAwait(false))
        {
            if (rows.Count == Limit)
            {
                isComplete = false;
                break;
            }

            rows.Add(row);
        }

        return new(result.Columns.Current, [.. rows], isComplete, message);
    }
}
