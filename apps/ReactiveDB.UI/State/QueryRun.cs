// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using ReactiveDB.UI.Data;
using ReactiveUI.Primitives.Signals;

namespace ReactiveDB.UI.State;

/// <summary>One execution of a script on a worker thread. Rows can be displayed while they arrive.</summary>
internal sealed class QueryRun : IAsyncDisposable
{
    /// <summary>Stops the source.</summary>
    private readonly CancellationTokenSource _canceling = new();

    /// <summary>Start time.</summary>
    private readonly long _started = Stopwatch.GetTimestamp();

    /// <summary>Received rows.</summary>
    private ResultBuffer? _buffer;

    /// <summary>Final duration in ticks, or zero while running.</summary>
    private long _elapsed;

    /// <summary>Initializes a new instance of the <see cref="QueryRun"/> class and starts it.</summary>
    /// <param name="session">Data source.</param>
    /// <param name="sql">Script.</param>
    /// <param name="limit">Rows to keep, or zero for all.</param>
    internal QueryRun(IDataSession session, string sql, int limit)
    {
        Sql = sql;
        Limit = limit == 0 ? int.MaxValue : limit;
        Completion = Task.Run(() => RunAsync(session));
    }

    /// <summary>Gets the script.</summary>
    internal string Sql { get; }

    /// <summary>Gets the largest number of rows kept.</summary>
    internal int Limit { get; }

    /// <summary>Gets the phase, changed from the worker thread.</summary>
    internal StateSignal<RunPhase> Phase { get; } = new(RunPhase.Running);

    /// <summary>Gets the worker, which never faults.</summary>
    internal Task Completion { get; }

    /// <summary>Gets the received rows, or null before the first row and for commands.</summary>
    internal ResultBuffer? Buffer => Volatile.Read(ref _buffer);

    /// <summary>Gets the rows changed by commands.</summary>
    internal long Affected { get; private set; }

    /// <summary>Gets a value indicating whether more rows were available.</summary>
    internal bool Truncated { get; private set; }

    /// <summary>Gets the failure message.</summary>
    internal string? Error { get; private set; }

    /// <summary>Gets a value indicating whether cancellation was requested.</summary>
    internal bool IsCanceling => _canceling.IsCancellationRequested;

    /// <summary>Gets the time spent so far.</summary>
    internal TimeSpan Elapsed => Interlocked.Read(ref _elapsed) is var ticks and not 0 ? TimeSpan.FromTicks(ticks) : Stopwatch.GetElapsedTime(_started);

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        Cancel();
        await Completion.ConfigureAwait(false);
        Phase.Dispose();
        _canceling.Dispose();
    }

    /// <summary>Requests cancellation without waiting for the source.</summary>
    internal void Cancel() => _ = _canceling.CancelAsync();

    /// <summary>Executes the script and publishes its outcome.</summary>
    /// <param name="session">Data source.</param>
    /// <returns>Completion of the run.</returns>
    private async Task RunAsync(IDataSession session)
    {
        var phase = RunPhase.Completed;
        try
        {
            var result = await session.ExecuteAsync(Sql, _canceling.Token).ConfigureAwait(false);
            Affected = result.Affected;
            if (result.Rows is { } rows)
            {
                await ReadAsync(rows).ConfigureAwait(false);
            }
        }
        catch (Exception error)
        {
            phase = IsCanceling ? RunPhase.Canceled : RunPhase.Failed;
            Error = ErrorText.For(error);
        }

        _ = Interlocked.Exchange(ref _elapsed, Math.Max(1, Stopwatch.GetElapsedTime(_started).Ticks));
        Phase.Value = phase;
    }

    /// <summary>Stores rows up to the limit, then closes the reader so that it holds no locks.</summary>
    /// <param name="rows">Lazy rows.</param>
    /// <returns>Completion of reading.</returns>
    private async Task ReadAsync(ResultSet rows)
    {
        var buffer = new ResultBuffer(rows.Columns);
        Volatile.Write(ref _buffer, buffer);
        await foreach (var row in rows.Rows.WithCancellation(_canceling.Token).ConfigureAwait(false))
        {
            if (buffer.Count == Limit)
            {
                Truncated = true;
                break;
            }

            buffer.Add(row);
        }
    }
}
