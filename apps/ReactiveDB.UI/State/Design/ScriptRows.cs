// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;

namespace ReactiveDB.UI.State.Design;

/// <summary>First rows of a result of a script.</summary>
/// <param name="Columns">Column names, which are empty when the script returned no rows.</param>
/// <param name="Rows">Values in column order.</param>
/// <param name="IsComplete">Whether these are all rows.</param>
/// <param name="Message">Messages of the source, or an empty text.</param>
internal sealed record ScriptRows(string[] Columns, object?[][] Rows, bool IsComplete, string Message)
{
    /// <summary>Most rows that are kept of a result.</summary>
    internal const int Limit = 1000;

    /// <summary>Most results that are kept.</summary>
    internal const int ResultLimit = 20;

    /// <summary>Runs a script and reads it to its end.</summary>
    /// <param name="session">Source.</param>
    /// <param name="sql">Script.</param>
    /// <param name="cancellationToken">Stops the script.</param>
    /// <returns>Every result with rows, or one without rows when there is none. A procedure can return rows of its own before the values of its output parameters.</returns>
    internal static async Task<IReadOnlyList<ScriptRows>> RunAsync(IDataSession session, string sql, CancellationToken cancellationToken)
    {
        var channel = session.OpenChannel();
        await using var owned = channel.ConfigureAwait(false);
        var results = new List<ScriptRows>();
        var message = string.Empty;
        await foreach (var result in channel.ExecuteAsync(sql, new(Limit + 1), cancellationToken).ConfigureAwait(false))
        {
            message = Join(message, result.Message);
            if (result.Rows is null)
            {
                continue;
            }

            if (results.Count == ResultLimit)
            {
                message = "More results follow. Open the call in the editor to read all of them.";
                continue;
            }

            results.Add(await ReadAsync(result.Rows, message, cancellationToken).ConfigureAwait(false));
            message = string.Empty;
        }

        if (results.Count == 0)
        {
            return [new([], [], true, message)];
        }

        results[^1] = results[^1] with { Message = Join(results[^1].Message, message) };
        return results;
    }

    /// <summary>Joins two messages.</summary>
    /// <param name="first">Message, or an empty text.</param>
    /// <param name="second">Later message, or null.</param>
    /// <returns>Both messages.</returns>
    private static string Join(string first, string? second) => string.IsNullOrEmpty(second) || first == second ? first : $"{first} {second}".TrimStart();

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
