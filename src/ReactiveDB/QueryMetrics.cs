// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Diagnostics.Metrics;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;

namespace ReactiveDB;

/// <summary>Records query enumeration measurements without query data.</summary>
internal sealed class QueryMetrics
{
    /// <summary>Process query metrics.</summary>
    private static readonly QueryMetrics Default = new("ReactiveDB.Query");

    /// <summary>Meter identity.</summary>
    private readonly string _meterName;

    /// <summary>Recoverable instrument initialization.</summary>
    private Lazy<Instruments> _instruments;

    /// <summary>Listener callback failure count.</summary>
    private long _listenerFailures;

    /// <summary>Initializes a new instance of the <see cref="QueryMetrics"/> class.</summary>
    /// <param name="meterName">Isolated meter identity.</param>
    internal QueryMetrics(string meterName)
    {
        ArgumentException.ThrowIfNullOrEmpty(meterName);
        _meterName = meterName;
        _instruments = new(Create);
    }

    /// <summary>Gets a value indicating whether measurements are requested.</summary>
    internal static bool Enabled => Default.IsEnabled;

    /// <summary>Gets a value indicating whether this instance has listeners.</summary>
    internal bool IsEnabled => GetInstruments() is { } instruments && (instruments.Duration.Enabled || instruments.Rows.Enabled || instruments.Executions.Enabled);

    /// <summary>Observes enumeration through the process meter.</summary>
    /// <param name="source">Source rows.</param>
    /// <param name="cancellationToken">Enumeration cancellation.</param>
    /// <returns>Observed rows.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static IAsyncEnumerable<IReadOnlyDictionary<string, object?>> Observe(
        IAsyncEnumerable<IReadOnlyDictionary<string, object?>> source,
        CancellationToken cancellationToken) =>
        Default.Enumerate(source, cancellationToken);

    /// <summary>Observes one actual enumeration.</summary>
    /// <param name="source">Rows to enumerate.</param>
    /// <param name="cancellationToken">Enumeration cancellation.</param>
    /// <returns>The original rows.</returns>
    internal IAsyncEnumerable<IReadOnlyDictionary<string, object?>> Enumerate(
        IAsyncEnumerable<IReadOnlyDictionary<string, object?>> source,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(source);
        return new ObservedRows(this, source, cancellationToken);
    }

    /// <summary>Publishes measurements while isolating listener failures.</summary>
    /// <param name="start">Start timestamp.</param>
    /// <param name="count">Rows delivered.</param>
    /// <param name="outcome">Fixed outcome label.</param>
    private void Record(long start, long count, string outcome)
    {
        var instruments = GetInstruments();
        if (instruments is null)
        {
            return;
        }

        var tag = new KeyValuePair<string, object?>("outcome", outcome);
        try
        {
            instruments.Duration.Record(Stopwatch.GetElapsedTime(start).TotalSeconds, tag);
            instruments.Rows.Record(count, tag);
            instruments.Executions.Add(1, tag);
        }
        catch (Exception error) when (ListenerFailed(error))
        {
            return;
        }
    }

    /// <summary>Isolates listener callback errors.</summary>
    /// <param name="error">Listener error.</param>
    /// <returns>Whether the callback error is handled.</returns>
    private bool ListenerFailed(Exception error)
    {
        ArgumentNullException.ThrowIfNull(error);
        _ = Interlocked.Increment(ref _listenerFailures);
        return true;
    }

    /// <summary>Gets instruments, retrying failed listener publication later.</summary>
    /// <returns>Available instruments.</returns>
    private Instruments? GetInstruments()
    {
        var current = Volatile.Read(ref _instruments);
        try
        {
            return current.Value;
        }
        catch (Exception error) when (ListenerFailed(error))
        {
            _ = Interlocked.CompareExchange(ref _instruments, new(Create), current);
            return null;
        }
    }

    /// <summary>Creates an isolated set of instruments.</summary>
    /// <returns>Created instruments.</returns>
    private Instruments Create()
    {
        var meter = new Meter(_meterName);
        try
        {
            return new(
                meter,
                meter.CreateHistogram<double>("reactivedb.query.duration", "s"),
                meter.CreateHistogram<long>("reactivedb.query.rows", "{row}"),
                meter.CreateCounter<long>("reactivedb.query.executions", "{query}"));
        }
        catch
        {
            meter.Dispose();
            throw;
        }
    }

    /// <summary>Creates independent observations with the combined cancellation token.</summary>
    /// <param name="metrics">Measurement owner.</param>
    /// <param name="source">Original rows.</param>
    /// <param name="queryToken">Query cancellation.</param>
    private sealed class ObservedRows(
        QueryMetrics metrics,
        IAsyncEnumerable<IReadOnlyDictionary<string, object?>> source,
        CancellationToken queryToken) : IAsyncEnumerable<IReadOnlyDictionary<string, object?>>
    {
        /// <summary>Creates an independent row enumerator.</summary>
        /// <param name="cancellationToken">Consumer cancellation.</param>
        /// <returns>Observed enumerator.</returns>
        public IAsyncEnumerator<IReadOnlyDictionary<string, object?>> GetAsyncEnumerator(CancellationToken cancellationToken)
        {
            CancellationTokenSource? linked = null;
            if (cancellationToken != queryToken && cancellationToken.CanBeCanceled)
            {
                if (queryToken.CanBeCanceled)
                {
                    linked = CancellationTokenSource.CreateLinkedTokenSource(queryToken, cancellationToken);
                    cancellationToken = linked.Token;
                }
            }
            else
            {
                cancellationToken = queryToken;
            }

            try
            {
                return new Observation(metrics, source.GetAsyncEnumerator(cancellationToken), linked);
            }
            catch
            {
                linked?.Dispose();
                throw;
            }
        }
    }

    /// <summary>Owns execution state and records after source cleanup.</summary>
    /// <param name="metrics">Measurement owner.</param>
    /// <param name="enumerator">Original source.</param>
    /// <param name="linked">Owned linked cancellation source.</param>
    private sealed class Observation(
        QueryMetrics metrics,
        IAsyncEnumerator<IReadOnlyDictionary<string, object?>> enumerator,
        CancellationTokenSource? linked) : IAsyncEnumerator<IReadOnlyDictionary<string, object?>>
    {
        /// <summary>Execution start.</summary>
        private long _start;

        /// <summary>Delivered rows.</summary>
        private long _count;

        /// <summary>Whether execution started.</summary>
        private bool _started;

        /// <summary>Whether cleanup started.</summary>
        private int _disposed;

        /// <summary>Fixed outcome label.</summary>
        private string _outcome = "disposed";

        /// <summary>Gets the current row.</summary>
        public IReadOnlyDictionary<string, object?> Current => enumerator.Current;

        /// <summary>Disposes the source and publishes the final outcome.</summary>
        /// <returns>Cleanup completion.</returns>
        public async ValueTask DisposeAsync()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0)
            {
                return;
            }

            try
            {
                await enumerator.DisposeAsync().ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                _outcome = "canceled";
                throw;
            }
            catch
            {
                _outcome = "failure";
                throw;
            }
            finally
            {
                linked?.Dispose();
                if (_started)
                {
                    metrics.Record(_start, _count, _outcome);
                }
            }
        }

        /// <summary>Advances the original source.</summary>
        /// <returns>Whether a row is available.</returns>
        public async ValueTask<bool> MoveNextAsync()
        {
            if (Volatile.Read(ref _disposed) != 0)
            {
                return false;
            }

            if (!_started)
            {
                _start = Stopwatch.GetTimestamp();
                _started = true;
            }

            ExceptionDispatchInfo? failure = null;
            try
            {
                if (await enumerator.MoveNextAsync().ConfigureAwait(false))
                {
                    _count++;
                    return true;
                }

                _outcome = "success";
            }
            catch (OperationCanceledException error)
            {
                _outcome = "canceled";
                failure = ExceptionDispatchInfo.Capture(error);
            }
            catch (Exception error)
            {
                _outcome = "failure";
                failure = ExceptionDispatchInfo.Capture(error);
            }

            await DisposeAsync().ConfigureAwait(false);
            failure?.Throw();
            return false;
        }
    }

    /// <summary>Owns one successfully published instrument set.</summary>
    /// <param name="Meter">Lifetime owner.</param>
    /// <param name="Duration">Duration histogram.</param>
    /// <param name="Rows">Row histogram.</param>
    /// <param name="Executions">Execution counter.</param>
    private sealed record Instruments(Meter Meter, Histogram<double> Duration, Histogram<long> Rows, Counter<long> Executions);
}
