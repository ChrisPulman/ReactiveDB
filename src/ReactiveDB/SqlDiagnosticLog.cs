// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Runtime.CompilerServices;
using Row = System.Collections.Generic.IReadOnlyDictionary<string, object?>;

namespace ReactiveDB;

/// <summary>Bounded session events with an independent sink failure counter.</summary>
internal sealed class SqlDiagnosticLog
{
    /// <summary>Mutation events.</summary>
    internal const string TransactionComponent = "transaction";

    /// <summary>Failure severity.</summary>
    private const string ErrorLevel = "error";

    /// <summary>Detailed diagnostic severity.</summary>
    private const string DebugLevel = "debug";

    /// <summary>Query events.</summary>
    private const string QueryComponent = "query";

    /// <summary>Label of an operation that ran out of time.</summary>
    private const string TimeoutEvent = "timeout";

    /// <summary>Allocates process-local session identifiers.</summary>
    private static long _next;

    /// <summary>Session identifier.</summary>
    private readonly long _session = Interlocked.Increment(ref _next);

    /// <summary>Serializes configuration and publication.</summary>
    private readonly Lock _gate = new();

    /// <summary>Oldest first, including events sent to other sinks.</summary>
    private readonly Queue<object?[]> _events = new();

    /// <summary>Published settings.</summary>
    private SqlLogSettings _settings = SqlLogSettings.Default;

    /// <summary>Number of evictions since opening.</summary>
    private long _dropped;

    /// <summary>Number of sink failures since opening.</summary>
    private long _failures;

    /// <summary>Gets or sets the host-authorized file directory.</summary>
    internal string Directory { get; set; } = string.Empty;

    /// <summary>Gets the current filters.</summary>
    internal SqlLogSettings Settings => Volatile.Read(ref _settings);

    /// <summary>Publishes a validated update and immediately applies a smaller bound.</summary>
    /// <param name="update">Setting change.</param>
    internal void Configure(Func<SqlLogSettings, SqlLogSettings> update)
    {
        lock (_gate)
        {
            var next = update(_settings);
            Volatile.Write(ref _settings, next);
            Trim();
        }
    }

    /// <summary>Copies references to immutable records before yielding to user code.</summary>
    /// <param name="token">Statement cancellation.</param>
    /// <returns>Stable event snapshot.</returns>
    internal IEnumerable<object?[]> Rows(CancellationToken token)
    {
        object?[][] snapshot;
        lock (_gate)
        {
            snapshot = _events.ToArray();
        }

        foreach (var row in snapshot)
        {
            token.ThrowIfCancellationRequested();
            yield return row;
        }
    }

    /// <summary>Gets counters independently of the selected output sink.</summary>
    /// <returns>One status row.</returns>
    internal object?[][] Status()
    {
        lock (_gate)
        {
            return [[_session, _settings.Capacity, _events.Count, _dropped, _failures]];
        }
    }

    /// <summary>Records a completed storage or mutation operation.</summary>
    /// <param name="context">Execution identity.</param>
    /// <param name="component">Engine component.</param>
    /// <param name="operation">Fixed engine event name.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void Completed(SqlTransactionContext context, string component, string operation) =>
        Publish(context, "info", component, operation);

    /// <summary>Records a finished transaction. An abandoned transaction is visible at the default level.</summary>
    /// <param name="context">Transaction identity, shared by each of its statements.</param>
    /// <param name="committed">Whether the transaction was published.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void Finished(SqlTransactionContext context, bool committed) =>
        Publish(context, committed ? DebugLevel : "info", TransactionComponent, committed ? "commit" : "rollback");

    /// <summary>Records a failed operation without copying its exception.</summary>
    /// <param name="context">Execution identity.</param>
    /// <param name="component">Engine component.</param>
    /// <param name="error">Failure to classify.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void Failed(SqlTransactionContext context, string component, Exception error) => Publish(context, ErrorLevel, component, Classify(error));

    /// <summary>Records an operation that its own deadline stopped, not its caller.</summary>
    /// <param name="context">Execution identity.</param>
    /// <param name="component">Engine component.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void TimedOut(SqlTransactionContext context, string component) => Publish(context, ErrorLevel, component, TimeoutEvent);

    /// <summary>Binds an execution without retaining its source in any event.</summary>
    /// <param name="sql">Original statement.</param>
    /// <param name="bind">Creates the pipeline for one execution.</param>
    /// <param name="limits">Execution budget.</param>
    /// <param name="token">Query cancellation.</param>
    /// <returns>Reusable query.</returns>
    internal IAsyncEnumerable<Row> Observe(string sql, Func<SqlTransactionContext, IAsyncEnumerable<Row>> bind, SqlStatementLimits? limits, CancellationToken token)
    {
        IAsyncEnumerable<Row> Start()
        {
            var context = new SqlTransactionContext().Statement(sql);
            var start = Stopwatch.GetTimestamp();
            var allocated = GC.GetTotalAllocatedBytes();
            Publish(context, DebugLevel, QueryComponent, "parse");
            try
            {
                using var scope = new SqlStatementLimits.Scope(limits);
                var rows = bind(context);
                Publish(context, DebugLevel, QueryComponent, "bound");
                Publish(context, DebugLevel, QueryComponent, "execute");
                return scope.Capture(Fetch(rows, context, start, allocated, token), token);
            }
            catch (Exception error)
            {
                Failed(context, QueryComponent, error);
                throw;
            }
        }

        return new SqlStatementRows(Start(), Start);
    }

    /// <summary>Uses a closed set of labels instead of copying exception data. A nested timeout decides the label.</summary>
    /// <param name="error">Failure to classify.</param>
    /// <returns>Constant event label.</returns>
    private static string Classify(Exception error) => error switch
    {
        TimeoutException or { InnerException: TimeoutException } => TimeoutEvent,
        OperationCanceledException => "cancelled",
        _ => "failed",
    };

    /// <summary>Observes streaming results without retaining fields.</summary>
    /// <param name="rows">Bound query.</param>
    /// <param name="context">Execution identity.</param>
    /// <param name="start">Monotonic start.</param>
    /// <param name="allocated">Initial process allocation counter.</param>
    /// <param name="token">Enumeration cancellation.</param>
    /// <returns>Unmodified rows.</returns>
    private async IAsyncEnumerable<Row> Fetch(IAsyncEnumerable<Row> rows, SqlTransactionContext context, long start, long allocated, [EnumeratorCancellation] CancellationToken token)
    {
        long count = 0;
        var cursor = rows.GetAsyncEnumerator(token);
        try
        {
            while (true)
            {
                try
                {
                    if (!await cursor.MoveNextAsync().ConfigureAwait(false))
                    {
                        break;
                    }
                }
                catch (Exception error)
                {
                    Failed(context, QueryComponent, error);
                    throw;
                }

                count++;
                yield return cursor.Current;
            }

            Publish(context, "info", QueryComponent, "fetch", count, Stopwatch.GetElapsedTime(start).Ticks, GC.GetTotalAllocatedBytes() - allocated);
        }
        finally
        {
            await cursor.DisposeAsync().ConfigureAwait(false);
        }
    }

    /// <summary>Appends only engine labels and numeric measurements.</summary>
    /// <param name="context">Execution identity.</param>
    /// <param name="severity">Event severity.</param>
    /// <param name="component">Engine component.</param>
    /// <param name="message">Constant event label.</param>
    /// <param name="count">Fetched rows.</param>
    /// <param name="elapsed">Elapsed ticks.</param>
    /// <param name="allocated">Process allocation delta.</param>
    private void Publish(SqlTransactionContext context, string severity, string component, string message, long count = 0, long elapsed = 0, long allocated = 0)
    {
        lock (_gate)
        {
            var options = _settings;
            if (!options.Enabled || (options.Component != "all" && options.Component != component)
                || (severity != ErrorLevel && options.Level != DebugLevel && severity != options.Level))
            {
                return;
            }

            var time = TimeProvider.System.GetUtcNow().UtcDateTime;
            var resources = SqlStatementLimits.Resources;
            var (peak, spill) = resources is null ? (0L, 0L) : (resources.PeakMemoryReservedBytes, resources.SpillBytesWritten);
            _events.Enqueue([time, severity, component, message, context.QueryIdentity, _session, context.Identity, count, elapsed, allocated, peak, spill]);
            Trim();
            if (options.Storage != "memory")
            {
                Write(options, FormattableString.Invariant(
                    $"{time:O} {severity} {component} {message} {context.QueryIdentity} {_session} {context.Identity} {count} {elapsed} {allocated} {peak} {spill}"));
            }
        }
    }

    /// <summary>Isolates external failures from the observed statement.</summary>
    /// <param name="options">Selected sink.</param>
    /// <param name="line">Safe event.</param>
    private void Write(SqlLogSettings options, string line)
    {
        try
        {
            SqlLogSink.Write(options.Storage, Directory, line, options.Flush);
        }
        catch (Exception)
        {
            _failures++;
        }
    }

    /// <summary>Evicts oldest entries.</summary>
    private void Trim()
    {
        while (_events.Count > _settings.Capacity)
        {
            _ = _events.Dequeue();
            _dropped++;
        }
    }
}
