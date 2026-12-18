// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics.Metrics;

namespace ReactiveDB.Tests;

/// <summary>Checks persistence observer isolation.</summary>
public sealed class PersistenceMetricsTests
{
    /// <summary>Checkpoint operation category.</summary>
    private const string Checkpoint = "checkpoint";

    /// <summary>Listener failures never escape recording.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task ThrowingObserversAreIsolated()
    {
        using var listener = new MeterListener
        {
            InstrumentPublished = static (instrument, observer) =>
            {
                if (instrument.Meter.Name == "ReactiveDB.Persistence")
                {
                    observer.EnableMeasurementEvents(instrument);
                }
            },
        };
        listener.SetMeasurementEventCallback<double>(static (_, _, _, _) => throw new InvalidOperationException("observer"));
        listener.SetMeasurementEventCallback<long>(static (_, _, _, _) => throw new InvalidOperationException("observer"));
        listener.Start();
        var started = PersistenceMetrics.Start();
        PersistenceMetrics.Complete(started, "commit", "failure");
        PersistenceMetrics.Complete(started, Checkpoint, "success");
        PersistenceMetrics.Complete(0, "commit", "canceled");
        await Assert.That(started).IsGreaterThan(0);
    }

    /// <summary>Successful listeners receive only bounded tags.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task MeasurementsHaveBoundedTags()
    {
        using var listener = new MeterListener
        {
            InstrumentPublished = static (instrument, observer) =>
            {
                if (instrument.Meter.Name == "ReactiveDB.Persistence")
                {
                    observer.EnableMeasurementEvents(instrument);
                }
            },
        };
        var observed = false;
        listener.SetMeasurementEventCallback<double>((_, _, tags, _) =>
        {
            observed = tags.Length == 2 && (string?)tags[0].Value == Checkpoint;
        });
        listener.SetMeasurementEventCallback<long>(static (_, _, _, _) => { });
        listener.Start();
        PersistenceMetrics.Complete(PersistenceMetrics.Start(), Checkpoint, "canceled");
        await Assert.That(observed).IsTrue();
    }

    /// <summary>Initialization faults disable instrumentation for that operation.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task InitializationFaultDisablesMeasurement()
    {
        await Assert.That(PersistenceMetrics.Start(static () => throw new InvalidOperationException("publication"))).IsEqualTo(0);
        await Assert.That(PersistenceMetrics.Start(static () => false)).IsEqualTo(0);
        await Assert.That(PersistenceMetrics.Start(static () => true)).IsGreaterThan(0);
        await Assert.That(static () => PersistenceMetrics.Start(null!)).Throws<ArgumentNullException>();
    }
}
