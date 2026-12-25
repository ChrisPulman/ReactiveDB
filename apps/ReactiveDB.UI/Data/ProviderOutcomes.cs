// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB.UI.Data;

/// <summary>Turns the results of one command into outcomes, including the rows changed by statements that have no result of their own.</summary>
/// <param name="connection">Connection that runs the command.</param>
/// <param name="unit">Statements sent at once.</param>
/// <param name="limit">Rows that the caller keeps of each result, or zero for all.</param>
/// <param name="canStop">Whether the command is a single statement whose unread rows can be left behind.</param>
internal sealed class ProviderOutcomes(ProviderConnection connection, ProviderUnit unit, int limit, bool canStop)
{
    /// <summary>Whether the source is a SQLite file, where each command is one statement.</summary>
    private readonly bool _isFile = connection.Dialect == ProviderDialect.Sqlite;

    /// <summary>Whether a result was reported.</summary>
    private bool _isReported;

    /// <summary>Changed rows that were reported or belong to a result.</summary>
    private long _counted;

    /// <summary>Changed rows that were not reported yet.</summary>
    private long _pending;

    /// <summary>Reads every result.</summary>
    /// <param name="reader">Reader positioned on the first result.</param>
    /// <param name="cancellationToken">Stops row reads.</param>
    /// <returns>Each result, and the rows changed by the statements between them.</returns>
    internal async IAsyncEnumerable<StatementResult> ReadAsync(ProviderReader reader, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        do
        {
            if (!reader.HasColumns || (_isFile && unit.IsAlteration))
            {
                continue;
            }

            if (Changes(reader) is { } changes)
            {
                yield return changes;
            }

            yield return Result(reader, cancellationToken);
            if (canStop && !reader.IsRead)
            {
                yield break;
            }

            await SkipAsync(reader).ConfigureAwait(false);
            _counted = reader.Settled;
        }
        while (await reader.NextResultAsync().ConfigureAwait(false));

        _pending = _isFile && _isReported ? 0 : reader.Affected - _counted;
    }

    /// <summary>Reports what remains after the reader was closed, when some providers send their warnings.</summary>
    /// <returns>The last outcome, or null when everything was reported.</returns>
    internal StatementResult? Rest()
    {
        var message = connection.Messages.Take();
        var hasOutcome = !_isReported || _pending > 0;
        return hasOutcome || message is not null ? new(unit.Sql, null, _pending, message) { IsNote = !hasOutcome } : null;
    }

    /// <summary>Receives the rest of a result, whose statement must complete.</summary>
    /// <param name="reader">Reader inside the result.</param>
    /// <returns>Completion of the result.</returns>
    private static async ValueTask SkipAsync(ProviderReader reader)
    {
        while (!reader.IsRead)
        {
            _ = await reader.ReadAsync().ConfigureAwait(false);
        }
    }

    /// <summary>Reports the rows changed by statements before a result.</summary>
    /// <param name="reader">Reader positioned on the result.</param>
    /// <returns>The outcome, or null when nothing was changed.</returns>
    private StatementResult? Changes(ProviderReader reader) =>
        _isFile || reader.Affected <= _counted ? null : new(unit.Sql, null, reader.Affected - _counted, connection.Messages.Take());

    /// <summary>Reports a result.</summary>
    /// <param name="reader">Reader positioned on the result.</param>
    /// <param name="cancellationToken">Stops row reads.</param>
    /// <returns>The outcome with its column names and lazy rows.</returns>
    private StatementResult Result(ProviderReader reader, CancellationToken cancellationToken)
    {
        _isReported = true;
        var columns = new ColumnNames();
        columns.Set(reader.Names());
        return new(unit.Sql, new(columns, RowsAsync(reader, cancellationToken)), 0, connection.Messages.Take());
    }

    /// <summary>Reads the rows of one result.</summary>
    /// <param name="reader">Reader positioned before the first row.</param>
    /// <param name="cancellationToken">Stops the enumeration.</param>
    /// <returns>Values in column order.</returns>
    private async IAsyncEnumerable<object?[]> RowsAsync(ProviderReader reader, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        // One row more than the limit tells the caller that the result is longer.
        for (long count = 0; limit == 0 || count <= limit; count++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!await reader.ReadAsync().ConfigureAwait(false))
            {
                yield break;
            }

            yield return reader.Values();
        }
    }
}
