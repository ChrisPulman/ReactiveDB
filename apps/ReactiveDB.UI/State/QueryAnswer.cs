// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;

namespace ReactiveDB.UI.State;

/// <summary>Answer of a source to a question of the application.</summary>
/// <param name="Value">First value, or null when there is none.</param>
/// <param name="Problem">Why the source did not answer, or null when it did.</param>
internal readonly record struct QueryAnswer(object? Value, string? Problem)
{
    /// <summary>Runs a statement and reads the first value of its first row.</summary>
    /// <param name="channel">Execution scope.</param>
    /// <param name="sql">Statement.</param>
    /// <param name="cancellationToken">Stops the statement.</param>
    /// <returns>The value, or the reason why there is none.</returns>
    internal static async Task<QueryAnswer> ReadAsync(IQueryChannel channel, string sql, CancellationToken cancellationToken)
    {
        object? value = null;
        try
        {
            await foreach (var result in channel.ExecuteAsync(sql, new(1), cancellationToken).ConfigureAwait(false))
            {
                if (result.Rows is not { } rows)
                {
                    continue;
                }

                await foreach (var row in rows.Rows.WithCancellation(cancellationToken).ConfigureAwait(false))
                {
                    value ??= row[0];
                }
            }

            return new(value, null);
        }
        catch (Exception error)
        {
            return new(null, ErrorText.For(error));
        }
    }
}
