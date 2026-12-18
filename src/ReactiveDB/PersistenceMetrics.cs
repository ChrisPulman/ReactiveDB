// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace ReactiveDB;

/// <summary>Records content-free persistence measurements.</summary>
internal static class PersistenceMetrics
{
    /// <summary>Serializes instrument initialization.</summary>
    private static readonly Lock Gate = new();

    /// <summary>Successfully published instruments.</summary>
    private static Instruments? _instruments;

    /// <summary>Counts isolated observer faults.</summary>
    private static long _observerFaults;

    /// <summary>Starts enabled measurements.</summary>
    /// <returns>Timestamp or zero.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static long Start() => Start(static () => GetInstruments().Duration.Enabled || GetInstruments().Failures.Enabled);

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
    internal static void Complete(long started, string operation, string outcome)
    {
        if (started == 0)
        {
            return;
        }

        try
        {
            GetInstruments().Duration.Record(Stopwatch.GetElapsedTime(started).TotalSeconds, new("operation", operation), new("outcome", outcome));
        }
        catch (Exception)
        {
            _ = Interlocked.Increment(ref _observerFaults);
        }

        if (outcome != "success")
        {
            try
            {
                GetInstruments().Failures.Add(1, new("operation", operation), new("outcome", outcome));
            }
            catch (Exception)
            {
                _ = Interlocked.Increment(ref _observerFaults);
            }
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
        }

        /// <summary>Gets operation latency.</summary>
        internal Histogram<double> Duration { get; }

        /// <summary>Gets failed operations including cancellations.</summary>
        internal Counter<long> Failures { get; }
    }
}
