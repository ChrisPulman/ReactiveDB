// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data.Common;

namespace ReactiveDB.UI.Data;

/// <summary>Reads the results of one command and turns stopped statements into cancellations.</summary>
internal sealed class ProviderReader : IAsyncDisposable
{
    /// <summary>Executed command.</summary>
    private readonly DbCommand _command;

    /// <summary>Provider reader.</summary>
    private readonly DbDataReader _reader;

    /// <summary>Counts the rows of each statement.</summary>
    private readonly ProviderCounts _counts;

    /// <summary>Stops the command, or null when the provider does.</summary>
    private readonly ProviderStop? _stop;

    /// <summary>Decides whether unread rows can be left behind, or null when the command must complete.</summary>
    private readonly Func<ValueTask<bool>>? _canStop;

    /// <summary>Stops every read.</summary>
    private readonly CancellationToken _cancellationToken;

    /// <summary>Whether a value could not be read, so that the rest is of no interest.</summary>
    private bool _isUnreadable;

    /// <summary>Initializes a new instance of the <see cref="ProviderReader"/> class.</summary>
    /// <param name="command">Executed command, owned by this instance.</param>
    /// <param name="reader">Open reader, owned by this instance.</param>
    /// <param name="counts">Counts the rows of each statement.</param>
    /// <param name="stop">Cancellation helper, or null.</param>
    /// <param name="canStop">Decides whether unread rows can be left behind, or null.</param>
    /// <param name="cancellationToken">Stops every read.</param>
    private ProviderReader(
        DbCommand command,
        DbDataReader reader,
        ProviderCounts counts,
        ProviderStop? stop,
        Func<ValueTask<bool>>? canStop,
        CancellationToken cancellationToken)
    {
        _command = command;
        _reader = reader;
        _counts = counts;
        _stop = stop;
        _canStop = canStop;
        _cancellationToken = cancellationToken;
        counts.Begin(Affected);
    }

    /// <summary>Gets a value indicating whether nothing is left to read, because the command ended or failed.</summary>
    internal bool IsFinished { get; private set; }

    /// <summary>Gets a value indicating whether the command was stopped before its end.</summary>
    internal bool IsStopped { get; private set; }

    /// <summary>Gets a value indicating whether the current result has columns.</summary>
    internal bool HasColumns => _reader.FieldCount != 0;

    /// <summary>Gets a value indicating whether every row of the current result was read.</summary>
    internal bool IsRead { get; private set; }

    /// <summary>Gets the number of rows changed so far.</summary>
    internal long Affected => Math.Max(0, _reader.RecordsAffected);

    /// <summary>Gets the number of rows changed up to the end of the current result, all of whose rows were read.</summary>
    internal long Settled => _counts.Settled(Affected);

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        try
        {
            await FinishAsync().ConfigureAwait(false);
        }
        finally
        {
            await CloseAsync().ConfigureAwait(false);
            await ReleaseAsync(_command, _stop).ConfigureAwait(false);
        }
    }

    /// <summary>Executes a command.</summary>
    /// <param name="command">Command, owned by the reader.</param>
    /// <param name="canStop">Decides whether unread rows can be left behind when the reader is disposed. Otherwise disposing completes the command and reports its failures.</param>
    /// <param name="cancellationToken">Stops the command and every later read.</param>
    /// <returns>The open reader.</returns>
    internal static async ValueTask<ProviderReader> OpenAsync(DbCommand command, Func<ValueTask<bool>>? canStop, CancellationToken cancellationToken)
    {
        var counts = ProviderCounts.For(command);
        var stop = ProviderStop.For(command, cancellationToken);
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            return new(command, reader, counts, stop, canStop, cancellationToken);
        }
        catch (Exception error)
        {
            await ReleaseAsync(command, stop).ConfigureAwait(false);
            if (ProviderFault.Translate(error, cancellationToken) is { } replacement)
            {
                throw replacement;
            }

            throw;
        }
    }

    /// <summary>Copies the column names of the current result.</summary>
    /// <returns>Names in order. Unnamed columns receive their position.</returns>
    internal string[] Names()
    {
        var names = new string[_reader.FieldCount];
        for (var index = 0; index < names.Length; index++)
        {
            var name = _reader.GetName(index);
            names[index] = name.Length == 0 ? $"column{index + 1}" : name;
        }

        return names;
    }

    /// <summary>Copies the current row.</summary>
    /// <returns>Values in column order.</returns>
    internal object?[] Values()
    {
        var values = new object?[_reader.FieldCount];
        _isUnreadable = true;
        for (var index = 0; index < values.Length; index++)
        {
            values[index] = ProviderCell.Read(_reader, index);
        }

        _isUnreadable = false;
        return values;
    }

    /// <summary>Moves to the next row.</summary>
    /// <returns>Whether there is one.</returns>
    internal async ValueTask<bool> ReadAsync()
    {
        IsRead = !await AdvanceAsync(false).ConfigureAwait(false);
        return !IsRead;
    }

    /// <summary>Moves to the next result and reports the failures of the statements before it.</summary>
    /// <returns>Whether there is one.</returns>
    internal async ValueTask<bool> NextResultAsync()
    {
        IsFinished = !await AdvanceAsync(true).ConfigureAwait(false);
        IsRead = false;
        _counts.Begin(Affected);
        return !IsFinished;
    }

    /// <summary>Releases a command after its cancellation helper stopped.</summary>
    /// <param name="command">Command.</param>
    /// <param name="stop">Cancellation helper, or null.</param>
    /// <returns>Completion of the release.</returns>
    private static async ValueTask ReleaseAsync(DbCommand command, ProviderStop? stop)
    {
        if (stop is not null)
        {
            await stop.DisposeAsync().ConfigureAwait(false);
        }

        await command.DisposeAsync().ConfigureAwait(false);
    }

    /// <summary>Moves to the next row or result.</summary>
    /// <param name="toResult">Whether the rest of the current result is skipped.</param>
    /// <returns>Whether there is one.</returns>
    private async ValueTask<bool> AdvanceAsync(bool toResult)
    {
        _cancellationToken.ThrowIfCancellationRequested();
        try
        {
            return await (toResult ? _reader.NextResultAsync(_cancellationToken) : _reader.ReadAsync(_cancellationToken)).ConfigureAwait(false);
        }
        catch (Exception error)
        {
            IsFinished = true;
            if (ProviderFault.Translate(error, _cancellationToken) is { } replacement)
            {
                throw replacement;
            }

            throw;
        }
    }

    /// <summary>Stops or completes a command whose results were not all read.</summary>
    /// <returns>Completion of the command.</returns>
    private async ValueTask FinishAsync()
    {
        if (IsFinished || (IsRead && _canStop is not null))
        {
            return;
        }

        if (_cancellationToken.IsCancellationRequested || (_canStop is not null && await _canStop().ConfigureAwait(false)))
        {
            // Closing a reader receives everything that is left, unless the command is canceled first.
            IsFinished = true;
            IsStopped = true;
            _command.Cancel();
            return;
        }

        while (!IsFinished && !_isUnreadable)
        {
            _ = await NextResultAsync().ConfigureAwait(false);
        }
    }

    /// <summary>Closes the provider reader. Its failures were reported by the reads before, or belong to an abandoned command.</summary>
    /// <returns>Completion of the attempt.</returns>
    private async ValueTask CloseAsync()
    {
        try
        {
            await _reader.DisposeAsync().ConfigureAwait(false);
        }
        catch (Exception error) when (error is DbException or InvalidOperationException or OperationCanceledException)
        {
            _ = error;
        }
    }
}
