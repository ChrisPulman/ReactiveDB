// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;

namespace ReactiveDB.UI.Tests.Data;

/// <summary>Runs scripts in the scope of an editor and describes what they report.</summary>
internal static class ChannelReader
{
    /// <summary>Runs a script and describes every outcome.</summary>
    /// <param name="channel">Open channel.</param>
    /// <param name="sql">Script.</param>
    /// <param name="options">Limits and parameters, or null for all rows.</param>
    /// <param name="cancellationToken">Stops the script.</param>
    /// <returns>One line for each outcome: "columns: rows" or "affected n", then any message in brackets.</returns>
    internal static async Task<string> RunAsync(IQueryChannel channel, string sql, ExecutionOptions? options = null, CancellationToken cancellationToken = default)
    {
        var lines = new List<string>();
        await foreach (var outcome in channel.ExecuteAsync(sql, options ?? ExecutionOptions.Everything, cancellationToken))
        {
            var text = outcome.Rows is { } rows
                ? $"{string.Join(',', rows.Columns.Current)}: {await SessionReader.TextAsync(rows.Rows)}"
                : $"affected {outcome.Affected}";
            lines.Add(outcome.Message is { } message ? $"{text} [{message}]" : text);
        }

        return string.Join('\n', lines);
    }

    /// <summary>Runs a script and counts the offered rows of every result.</summary>
    /// <param name="channel">Open channel.</param>
    /// <param name="sql">Script.</param>
    /// <param name="limit">Rows to keep of each result.</param>
    /// <returns>Row counts, and "affected n" for changes.</returns>
    internal static async Task<string> CountAsync(IQueryChannel channel, string sql, int limit)
    {
        var lines = new List<string>();
        await foreach (var outcome in channel.ExecuteAsync(sql, new(limit), CancellationToken.None))
        {
            if (outcome.Rows is not { } rows)
            {
                lines.Add($"affected {outcome.Affected}");
                continue;
            }

            var count = 0;
            await foreach (var row in rows.Rows)
            {
                count += row.Length == 0 ? 0 : 1;
            }

            lines.Add($"{count}");
        }

        return string.Join(' ', lines);
    }
}
