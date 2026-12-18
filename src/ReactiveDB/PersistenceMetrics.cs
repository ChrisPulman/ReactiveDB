// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace ReactiveDB;

/// <summary>Records content-free persistence measurements.</summary>
internal static class PersistenceMetrics
{
    /// <summary>Operation tag name.</summary>
    private const string OperationTag = "operation";

    /// <summary>Outcome tag name.</summary>
    private const string OutcomeTag = "outcome";

    /// <summary>Serializes instrument initialization.</summary>
    private static readonly Lock Gate = new();

    /// <summary>Successfully published instruments.</summary>
    private static Instruments? _instruments;

    /// <summary>Counts isolated observer faults.</summary>
    private static long _observerFaults;

    /// <summary>Starts enabled measurements.</summary>
    /// <returns>Timestamp or zero.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static long Start() => Start(static () => GetInstruments().Enabled);

    /// <summary>Safely probes instrument availability.</summary>
    /// <param name="isEnabled">Instrument availability probe.</param>
    /// <returns>Timestamp or zero.</returns>
    internal static long Start(Func<bool> isEnabled)
    {
        ArgumentNullException.ThrowIfNull(isEnabled);
        try
        {
            return isEnabled() ? Stopwatch.GetTimestamp() : 0;
        }
        catch (Exception)
        {
            _ = Interlocked.Increment(ref _observerFaults);
            return 0;
        }
    }

    /// <summary>Records completion independently of storage success.</summary>
    /// <param name="started">Start timestamp.</param>
    /// <param name="operation">Operation category.</param>
    /// <param name="outcome">Outcome category.</param>
    /// <param name="reason">Bounded failure reason category, ignored on success.</param>
    internal static void Complete(long started, string operation, string outcome, string reason)
    {
        if (started == 0)
        {
            return;
        }

        Record(null, Stopwatch.GetElapsedTime(started).TotalSeconds, operation, OutcomeTag, outcome);
        if (outcome == "success")
        {
            return;
        }

        Record(static instruments => instruments.Failures, 1, operation, OutcomeTag, outcome);
        Record(static instruments => instruments.FailureReasons, 1, operation, "reason", reason);
    }

    /// <summary>Records one measurement, isolating listener faults per instrument.</summary>
    /// <param name="counter">Counter selector, or <see langword="null"/> for latency.</param>
    /// <param name="value">Elapsed seconds for latency; ignored for counters.</param>
    /// <param name="operation">Operation category.</param>
    /// <param name="key">Category tag name.</param>
    /// <param name="category">Category tag value.</param>
    private static void Record(Func<Instruments, Counter<long>>? counter, double value, string operation, string key, string category)
    {
        try
        {
            var instruments = GetInstruments();
            KeyValuePair<string, object?> operationTag = new(OperationTag, operation);
            KeyValuePair<string, object?> categoryTag = new(key, category);
            if (counter is null)
            {
                instruments.Duration.Record(value, operationTag, categoryTag);
            }
            else
            {
                counter(instruments).Add(1, operationTag, categoryTag);
            }
        }
        catch (Exception)
        {
            _ = Interlocked.Increment(ref _observerFaults);
        }
    }

    /// <summary>Initializes instruments lazily and retries failed publication.</summary>
    /// <returns>Published instruments.</returns>
    private static Instruments GetInstruments()
    {
        if (Volatile.Read(ref _instruments) is { } instruments)
        {
            return instruments;
        }

        lock (Gate)
        {
            return _instruments ??= new Instruments();
        }
    }

    /// <summary>Isolates instrument publication from storage.</summary>
    private sealed class Instruments
    {
        /// <summary>Independent persistence meter.</summary>
        private static readonly Meter Meter = new("ReactiveDB.Persistence");

        /// <summary>Initializes a new instance of the <see cref="Instruments"/> class.</summary>
        public Instruments()
        {
            Duration = Meter.CreateHistogram<double>("reactivedb.persistence.duration", "s");
            Failures = Meter.CreateCounter<long>("reactivedb.persistence.failures", "{operation}");
            FailureReasons = Meter.CreateCounter<long>("reactivedb.persistence.failure_reasons", "{operation}");
        }

        /// <summary>Gets a value indicating whether any instrument has a listener.</summary>
        internal bool Enabled => Duration.Enabled || Failures.Enabled || FailureReasons.Enabled;

        /// <summary>Gets operation latency.</summary>
        internal Histogram<double> Duration { get; }

        /// <summary>Gets failed operations including cancellations.</summary>
        internal Counter<long> Failures { get; }

        /// <summary>Gets failed operations by bounded reason category.</summary>
        internal Counter<long> FailureReasons { get; }
    }
}
