// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Links;
using ReactiveDB.UI.Data.Results;
using ReactiveUI.Primitives.Signals;

namespace ReactiveDB.UI.State;

/// <summary>One execution of a script on a worker thread. Its outcomes and rows can be displayed while they arrive.</summary>
internal sealed class QueryRun : IAsyncDisposable
{
    /// <summary>Results kept from one run. A longer strip of results could not be used, and each of them needs some memory.</summary>
    internal const int MaximumResults = 100;

    /// <summary>Commands listed one by one. Later ones are only counted.</summary>
    internal const int MaximumOutcomes = 1000;

    /// <summary>Stops the source.</summary>
    private readonly CancellationTokenSource _canceling = new();

    /// <summary>Encoded rows of every result.</summary>
    private readonly ResultStorage _storage;

    /// <summary>Limits and parameters.</summary>
    private readonly ExecutionOptions _options;

    /// <summary>Start time.</summary>
    private readonly long _started = Stopwatch.GetTimestamp();

    /// <summary>Start time of the current statement. Used by the worker only.</summary>
    private long _statementStarted;

    /// <summary>Published outcomes, replaced for each change.</summary>
    private QueryOutcome[] _outcomes = [];

    /// <summary>Result of a statement that failed before its first row. It is not published any more, but a view can still show its columns.</summary>
    private ResultPages? _failed;

    /// <summary>Number of results with rows. Used by the worker only.</summary>
    private int _results;

    /// <summary>Rows changed by every command.</summary>
    private long _affected;

    /// <summary>Final duration in ticks, or zero while running.</summary>
    private long _elapsed;

    /// <summary>Initializes a new instance of the <see cref="QueryRun"/> class and starts it.</summary>
    /// <param name="channel">Execution scope of the editor. It must not run anything else.</param>
    /// <param name="sql">Script.</param>
    /// <param name="options">Rows to keep from each result, or zero for all, and parameters.</param>
    /// <param name="storage">Storage for the rows, released with this run, or null for the ordinary limits.</param>
    /// <param name="track">Runs the script and remembers what it changed, or null.</param>
    internal QueryRun(IQueryChannel channel, string sql, ExecutionOptions options, ResultStorage? storage = null, Func<Func<CancellationToken, ValueTask>, CancellationToken, ValueTask>? track = null)
    {
        Sql = sql;
        _options = options;
        _storage = storage ?? new();
        _statementStarted = _started;
        Completion = Task.Run(() => RunAsync(channel, track));
    }

    /// <summary>Gets the script.</summary>
    internal string Sql { get; }

    /// <summary>Gets the phase, changed from the worker thread. Do not read it after this instance was disposed.</summary>
    internal StateSignal<RunPhase> Phase { get; } = new(RunPhase.Running);

    /// <summary>Gets the worker, which never faults.</summary>
    internal Task Completion { get; }

    /// <summary>Gets the outcomes so far. The last one can still receive rows.</summary>
    internal IReadOnlyList<QueryOutcome> Outcomes => Volatile.Read(ref _outcomes);

    /// <summary>Gets the rows of the latest result, or null when no statement returned rows.</summary>
    internal ResultPages? Rows => Array.FindLast(Volatile.Read(ref _outcomes), static outcome => outcome.Rows is not null)?.Rows;

    /// <summary>Gets the rows changed by all commands.</summary>
    internal long Affected => Interlocked.Read(ref _affected);

    /// <summary>Gets the failure, or null.</summary>
    internal Exception? Failure { get; private set; }

    /// <summary>Gets the failure message.</summary>
    internal string? Error => Failure is null ? null : ErrorText.For(Failure);

    /// <summary>Gets a value indicating whether cancellation was requested.</summary>
    internal bool IsCanceling => _canceling.IsCancellationRequested;

    /// <summary>Gets the time spent so far.</summary>
    internal TimeSpan Elapsed => Interlocked.Read(ref _elapsed) is var ticks and not 0 ? TimeSpan.FromTicks(ticks) : Stopwatch.GetElapsedTime(_started);

    /// <summary>Gets the memory used by the rows.</summary>
    internal long MemoryBytes => _storage.MemoryBytes;

    /// <summary>Gets the temporary disk space used by the rows.</summary>
    internal long FileBytes => _storage.FileBytes;

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        Cancel();
        await Completion.ConfigureAwait(false);
        foreach (var outcome in Outcomes)
        {
            outcome.Rows?.Dispose();
        }

        _failed?.Dispose();

        _storage.Dispose();
        Phase.Dispose();
        _canceling.Dispose();
    }

    /// <summary>Requests cancellation without waiting for the source.</summary>
    internal void Cancel() => _ = _canceling.CancelAsync();

    /// <summary>Gets the rows of the last result for work that must not use only a part of them.</summary>
    /// <returns>The rows.</returns>
    /// <exception cref="InputException">There is no result, its rows did not fit, or it was stopped before its end.</exception>
    internal ResultPages CompleteRows() => Array.FindLast(Volatile.Read(ref _outcomes), static outcome => outcome.Rows is not null) switch
    {
        { Rows: { } rows, IsWhole: true } => rows,
        { Rows: { } rows, Truncated: false } => throw new InputException($"The query stopped after {StatusText.Rows(rows.Count)}, so the result is not complete. Run it again."),
        { Rows: { } rows } => throw new InputException($"Only the first {StatusText.Rows(rows.Count)} of the result could be read: {rows.Problem ?? "the limit was reached"}."),
        _ => throw new InputException("The query returned no rows."),
    };

    /// <summary>Adds the reason why rows are missing to the text of the source.</summary>
    /// <param name="outcome">Outcome.</param>
    /// <param name="pages">Stored rows.</param>
    /// <returns>Complete text, or null.</returns>
    private static string? Note(QueryOutcome outcome, ResultPages pages) =>
        pages.Problem is { } problem ? Join(outcome.Message, $"Showing the first {StatusText.Rows(pages.Count)}: {problem}.") : outcome.Message;

    /// <summary>Adds a line to the text of an outcome.</summary>
    /// <param name="text">Text, or null.</param>
    /// <param name="line">Another line.</param>
    /// <returns>Both.</returns>
    private static string? Join(string? text, string? line) => text is null ? line : $"{text}{Environment.NewLine}{line}";

    /// <summary>Reports whether a failure is only the consequence of a cancellation. Providers use their own exceptions for it.</summary>
    /// <param name="error">Failure.</param>
    /// <returns>Whether nothing else went wrong. A command that may have been executed is never only canceled.</returns>
    private bool IsStop(Exception error) => error is not UncertainCommandException && (IsCanceling || error is OperationCanceledException);

    /// <summary>Executes the script and records how it ended.</summary>
    /// <param name="channel">Execution scope.</param>
    /// <param name="track">Runs the script and remembers what it changed, or null.</param>
    /// <returns>Completion of the run.</returns>
    private async Task RunAsync(IQueryChannel channel, Func<Func<CancellationToken, ValueTask>, CancellationToken, ValueTask>? track)
    {
        var phase = RunPhase.Completed;
        try
        {
            if (track is null)
            {
                await ReceiveAsync(channel, _canceling.Token).ConfigureAwait(false);
            }
            else
            {
                await track(token => ReceiveAsync(channel, token), _canceling.Token).ConfigureAwait(false);
            }

            // A source can end quietly when it is stopped, and then rows are missing. A cancellation that comes after the last answer has stopped nothing.
            phase = Array.Exists(_outcomes, static outcome => outcome.IsStopped) ? RunPhase.Canceled : phase;
        }
        catch (Exception error)
        {
            phase = IsStop(error) ? RunPhase.Canceled : RunPhase.Failed;
            Failure = error;
        }

        _ = Interlocked.Exchange(ref _elapsed, Math.Max(1, Stopwatch.GetElapsedTime(_started).Ticks));
        Phase.Value = phase;
    }

    /// <summary>Executes the script and publishes its outcomes.</summary>
    /// <param name="channel">Execution scope.</param>
    /// <param name="cancellationToken">Stops the script.</param>
    /// <returns>Completion of the script.</returns>
    private async ValueTask ReceiveAsync(IQueryChannel channel, CancellationToken cancellationToken)
    {
        // One row more than the limit shows whether the result is complete.
        var limit = _options.RowLimit is 0 or int.MaxValue ? 0 : _options.RowLimit + 1;
        await foreach (var result in channel.ExecuteAsync(Sql, _options with { RowLimit = limit }, cancellationToken).WithCancellation(cancellationToken).ConfigureAwait(false))
        {
            await ReceiveAsync(result).ConfigureAwait(false);
            _statementStarted = Stopwatch.GetTimestamp();
        }
    }

    /// <summary>Publishes one outcome.</summary>
    /// <param name="result">Outcome of the source.</param>
    /// <returns>Completion of reading.</returns>
    private async Task ReceiveAsync(StatementResult result)
    {
        if (result.IsNote && _outcomes is [.., var last])
        {
            Replace(last with { Message = Join(last.Message, result.Message) });
        }
        else if (result.Rows is not { } rows)
        {
            _ = Interlocked.Add(ref _affected, Math.Max(0, result.Affected));
            AddCommand(new(result.Sql, null, Math.Max(0, result.Affected), result.Message, false, Stopwatch.GetElapsedTime(_statementStarted)));
        }
        else if (_results == MaximumResults)
        {
            AddCommand(new(result.Sql, null, 0, $"This result is not shown, because one run keeps {MaximumResults} results.", true, Stopwatch.GetElapsedTime(_statementStarted)));
        }
        else
        {
            _results++;
            await ReadAsync(result, rows).ConfigureAwait(false);
        }
    }

    /// <summary>Stores rows up to the limit, then closes the reader so that it holds no locks.</summary>
    /// <param name="result">Outcome of the source.</param>
    /// <param name="rows">Lazy rows.</param>
    /// <returns>Completion of reading.</returns>
    private async Task ReadAsync(StatementResult result, ResultSet rows)
    {
        var pages = new ResultPages(rows.Columns, _storage);
        var outcome = new QueryOutcome(result.Sql, pages, 0, result.Message);
        Append(outcome);
        var limit = _options.RowLimit == 0 ? int.MaxValue : _options.RowLimit;
        var truncated = false;
        var ended = false;
        try
        {
            await foreach (var row in rows.Rows.WithCancellation(_canceling.Token).ConfigureAwait(false))
            {
                truncated = pages.Count == limit || !pages.Add(row);
                if (truncated)
                {
                    break;
                }
            }

            // A source can also end quietly when it is stopped.
            ended = truncated || !IsCanceling;
        }
        finally
        {
            pages.Complete();
            if (ended || IsCanceling || pages.Count != 0)
            {
                Replace(outcome with { Truncated = truncated, Message = Note(outcome, pages), Duration = Stopwatch.GetElapsedTime(_statementStarted), IsStopped = !ended });
            }
            else
            {
                Volatile.Write(ref _outcomes, _outcomes[..^1]);
                _failed = pages;
            }
        }
    }

    /// <summary>Publishes a command. A script with many thousand statements only counts the later ones.</summary>
    /// <param name="outcome">Outcome without rows.</param>
    private void AddCommand(QueryOutcome outcome)
    {
        if (_outcomes.Length < MaximumOutcomes)
        {
            Append(outcome);
            return;
        }

        var last = _outcomes[^1];
        Replace(last with
        {
            Affected = last.Affected + outcome.Affected,
            Message = $"Later statements are counted together, because one run lists {MaximumOutcomes:N0} of them.",
            Duration = (last.Duration ?? default) + (outcome.Duration ?? default),
        });
    }

    /// <summary>Publishes another outcome.</summary>
    /// <param name="outcome">Outcome.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private void Append(QueryOutcome outcome) => Volatile.Write(ref _outcomes, [.. _outcomes, outcome]);

    /// <summary>Publishes a change of the latest outcome.</summary>
    /// <param name="outcome">Changed outcome.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private void Replace(QueryOutcome outcome) => Volatile.Write(ref _outcomes, [.. _outcomes.AsSpan(0, _outcomes.Length - 1), outcome]);
}
