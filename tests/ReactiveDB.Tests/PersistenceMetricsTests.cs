// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics.Metrics;

namespace ReactiveDB.Tests;

/// <summary>Checks persistence observer isolation.</summary>
[NotInParallel]
public sealed class PersistenceMetricsTests
{
    /// <summary>Persistence meter name.</summary>
    private const string MeterName = "ReactiveDB.Persistence";

    /// <summary>Cancellation outcome.</summary>
    private const string Canceled = "canceled";

    /// <summary>Checkpoint operation category.</summary>
    private const string Checkpoint = "checkpoint";

    /// <summary>Listener failures never escape recording.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task ThrowingObserversAreIsolated()
    {
        using var listener = new MeterListener { InstrumentPublished = EnablePersistence };
        listener.SetMeasurementEventCallback<double>(static (_, _, _, _) => throw new InvalidOperationException("observer"));
        listener.SetMeasurementEventCallback<long>(static (_, _, _, _) => throw new InvalidOperationException("observer"));
        listener.Start();
        var started = PersistenceMetrics.Start();
        PersistenceMetrics.Complete(started, "commit", "failure");
        PersistenceMetrics.Complete(started, Checkpoint, "success");
        PersistenceMetrics.Complete(0, "commit", Canceled);
        await Assert.That(started).IsGreaterThan(0);
    }

    /// <summary>Successful listeners receive only bounded tags.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task MeasurementsHaveBoundedTags()
    {
        using var listener = new MeterListener { InstrumentPublished = EnablePersistence };
        var observed = false;
        listener.SetMeasurementEventCallback<double>((_, _, tags, _) =>
        {
            observed = tags.Length == 2 && (string?)tags[0].Value == Checkpoint;
        });
        listener.SetMeasurementEventCallback<long>(static (_, _, _, _) => { });
        listener.Start();
        PersistenceMetrics.Complete(PersistenceMetrics.Start(), Checkpoint, Canceled);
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

    /// <summary>Each instrument independently enables timing and disabled collectors skip timing.</summary>
    /// <param name="durationEnabled">Whether to collect latency.</param>
    /// <param name="failuresEnabled">Whether to collect failures.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(false, false)]
    [Arguments(true, false)]
    [Arguments(false, true)]
    [Arguments(true, true)]
    public async Task InstrumentsIndependentlyEnableTiming(bool durationEnabled, bool failuresEnabled)
    {
        using var listener = new MeterListener
        {
            InstrumentPublished = (instrument, observer) =>
            {
                if (instrument.Meter.Name == MeterName
                    && ((durationEnabled && instrument.Name == "reactivedb.persistence.duration")
                    || (failuresEnabled && instrument.Name == "reactivedb.persistence.failures")))
                {
                    observer.EnableMeasurementEvents(instrument);
                }
            },
        };
        long failures = 0;
        listener.SetMeasurementEventCallback<long>((_, measurement, _, _) => failures += measurement);
        listener.Start();
        var started = PersistenceMetrics.Start();
        await Assert.That(started > 0).IsEqualTo(durationEnabled || failuresEnabled);
        PersistenceMetrics.Complete(started, Checkpoint, Canceled);
        await Assert.That(failures).IsEqualTo(failuresEnabled ? 1L : 0L);
    }

    /// <summary>Enables only persistence instruments.</summary>
    /// <param name="instrument">Published instrument.</param>
    /// <param name="observer">Collecting listener.</param>
    private static void EnablePersistence(Instrument instrument, MeterListener observer)
    {
        if (instrument.Meter.Name == MeterName)
        {
            observer.EnableMeasurementEvents(instrument);
        }
    }
}
