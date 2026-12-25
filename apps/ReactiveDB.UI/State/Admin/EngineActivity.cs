// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics.Metrics;
using ReactiveDB.UI.Data.Admin;

namespace ReactiveDB.UI.State.Admin;

/// <summary>Counts the queries and commits of ReactiveDB per minute for the last hour. The engine reports them for the whole application.</summary>
internal sealed class EngineActivity : IDisposable
{
    /// <summary>Minutes that are kept.</summary>
    internal const int Minutes = 60;

    /// <summary>Meter of queries.</summary>
    private const string QueryMeter = "ReactiveDB.Query";

    /// <summary>Meter of commits and checkpoints.</summary>
    private const string FileMeter = "ReactiveDB.Persistence";

    /// <summary>Instrument with the duration of a query in seconds.</summary>
    private const string QueryDuration = "reactivedb.query.duration";

    /// <summary>Instrument with the number of returned rows.</summary>
    private const string QueryRows = "reactivedb.query.rows";

    /// <summary>Instrument with the duration of a commit or checkpoint in seconds.</summary>
    private const string SaveDuration = "reactivedb.persistence.duration";

    /// <summary>Tag that tells how an operation ended.</summary>
    private const string Outcome = "outcome";

    /// <summary>Value of <see cref="Outcome"/> for a failure.</summary>
    private const string Failure = "failure";

    /// <summary>Tells the present minute.</summary>
    private readonly TimeProvider _time;

    /// <summary>Receives measurements.</summary>
    private readonly MeterListener _listener = new();

    /// <summary>Protects the counters.</summary>
    private readonly Lock _gate = new();

    /// <summary>Counters by minute, used in turn.</summary>
    private readonly ActivityMinute[] _minutes = new ActivityMinute[Minutes];

    /// <summary>Initializes a new instance of the <see cref="EngineActivity"/> class and starts counting.</summary>
    /// <param name="time">Clock.</param>
    internal EngineActivity(TimeProvider time)
    {
        _time = time;
        _listener.InstrumentPublished = static (instrument, listener) =>
        {
            if (instrument.Meter.Name is QueryMeter or FileMeter)
            {
                listener.EnableMeasurementEvents(instrument);
            }
        };
        _listener.SetMeasurementEventCallback<double>((instrument, value, tags, _) => OnDuration(instrument.Name, value, tags));
        _listener.SetMeasurementEventCallback<long>((instrument, value, _, _) => OnCount(instrument.Name, value));
        _listener.Start();
    }

    /// <summary>Gets the counters of this application.</summary>
    internal static EngineActivity Shared { get; } = new(TimeProvider.System);

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public void Dispose() => _listener.Dispose();

    /// <summary>Lists the minutes in which something happened.</summary>
    /// <returns>Newest minute first.</returns>
    internal AdminTable Read()
    {
        var now = Minute();
        var rows = new List<object?[]>();
        lock (_gate)
        {
            for (var minute = now; minute > now - Minutes; minute--)
            {
                var entry = _minutes[minute % Minutes];
                if (entry.Minute == minute && entry.Queries + entry.Saves != 0)
                {
                    rows.Add(entry.Values());
                }
            }
        }

        return new(ActivityMinute.Columns, [.. rows]);
    }

    /// <summary>Gets the number of the present minute.</summary>
    /// <returns>Minutes since the start of the calendar.</returns>
    private long Minute() => _time.GetUtcNow().Ticks / TimeSpan.TicksPerMinute;

    /// <summary>Counts a finished operation.</summary>
    /// <param name="instrument">Instrument name.</param>
    /// <param name="seconds">Duration.</param>
    /// <param name="tags">Tags of the measurement.</param>
    private void OnDuration(string instrument, double seconds, ReadOnlySpan<KeyValuePair<string, object?>> tags)
    {
        var failed = false;
        foreach (var (name, value) in tags)
        {
            failed |= name is Outcome && value is Failure;
        }

        lock (_gate)
        {
            ref var entry = ref Entry();
            entry = instrument switch
            {
                QueryDuration => entry.WithQuery(seconds, failed),
                SaveDuration => entry.WithSave(seconds, failed),
                _ => entry,
            };
        }
    }

    /// <summary>Counts returned rows.</summary>
    /// <param name="instrument">Instrument name.</param>
    /// <param name="value">Number.</param>
    private void OnCount(string instrument, long value)
    {
        if (instrument is not QueryRows)
        {
            return;
        }

        lock (_gate)
        {
            ref var entry = ref Entry();
            entry = entry with { Rows = entry.Rows + value };
        }
    }

    /// <summary>Gets the counters of the present minute. The caller holds the gate.</summary>
    /// <returns>The counters, which are empty when the minute has just started.</returns>
    private ref ActivityMinute Entry()
    {
        var minute = Minute();
        ref var entry = ref _minutes[minute % Minutes];
        if (entry.Minute != minute)
        {
            entry = new(minute);
        }

        return ref entry;
    }
}
