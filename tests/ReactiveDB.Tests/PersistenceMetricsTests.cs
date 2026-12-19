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

    /// <summary>Commit operation category.</summary>
    private const string Commit = "commit";

    /// <summary>Failure outcome.</summary>
    private const string Failure = "failure";

    /// <summary>Failure counter name.</summary>
    private const string Failures = "reactivedb.persistence.failures";

    /// <summary>Failure reason counter name.</summary>
    private const string FailureReasons = "reactivedb.persistence.failure_reasons";

    /// <summary>Operation latency histogram name.</summary>
    private const string Duration = "reactivedb.persistence.duration";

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
        PersistenceMetrics.Complete(started, Commit, Failure, "io");
        PersistenceMetrics.Complete(started, Checkpoint, "success", "other");
        PersistenceMetrics.Complete(0, Commit, Canceled, Canceled);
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
        PersistenceMetrics.Complete(PersistenceMetrics.Start(), Checkpoint, Canceled, Canceled);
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
    /// <param name="reasonsEnabled">Whether to collect failure reasons.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(false, false, false)]
    [Arguments(true, false, false)]
    [Arguments(false, true, false)]
    [Arguments(true, true, false)]
    [Arguments(false, false, true)]
    public async Task InstrumentsIndependentlyEnableTiming(bool durationEnabled, bool failuresEnabled, bool reasonsEnabled)
    {
        using var listener = new MeterListener
        {
            InstrumentPublished = (instrument, observer) =>
            {
                if (instrument.Meter.Name == MeterName
                    && ((durationEnabled && instrument.Name == "reactivedb.persistence.duration")
                    || (failuresEnabled && instrument.Name == Failures)
                    || (reasonsEnabled && instrument.Name == FailureReasons)))
                {
                    observer.EnableMeasurementEvents(instrument);
                }
            },
        };
        long failures = 0;
        long reasons = 0;
        listener.SetMeasurementEventCallback<long>((instrument, measurement, _, _) =>
        {
            if (instrument.Name == Failures)
            {
                failures += measurement;
            }
            else
            {
                reasons += measurement;
            }
        });
        listener.Start();
        var started = PersistenceMetrics.Start();
        await Assert.That(started > 0).IsEqualTo(durationEnabled || failuresEnabled || reasonsEnabled);
        PersistenceMetrics.Complete(started, Checkpoint, Canceled, Canceled);
        await Assert.That(failures).IsEqualTo(failuresEnabled ? 1L : 0L);
        await Assert.That(reasons).IsEqualTo(reasonsEnabled ? 1L : 0L);
    }

    /// <summary>Storage failures are classified into bounded reasons without altering propagation.</summary>
    /// <param name="checkpoint">Whether to fail a checkpoint instead of a commit.</param>
    /// <param name="kind">Injected failure kind.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(false, "permission_denied")]
    [Arguments(false, "io")]
    [Arguments(false, Canceled)]
    [Arguments(false, "other")]
    [Arguments(true, "permission_denied")]
    [Arguments(true, "io")]
    [Arguments(true, Canceled)]
    [Arguments(true, "other")]
    public async Task StorageFailuresReportBoundedReasons(bool checkpoint, string kind)
    {
        const string Secret = "secret-row-content";
        Exception failure = kind switch
        {
            "permission_denied" => new UnauthorizedAccessException(Secret),
            "io" => new IOException(Secret),
            Canceled => new OperationCanceledException(Secret),
            _ => new InvalidOperationException(Secret),
        };
        var operation = checkpoint ? Checkpoint : Commit;
        var directory = Directory.CreateTempSubdirectory();
        var path = Path.Combine(directory.FullName, $"{Secret}.dbrx");
        var measurements = new List<(string Instrument, KeyValuePair<string, object?>[] Tags)>();
        try
        {
            await using (var original = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None))
            {
                _ = await original.ExecuteSqlAsync("CREATE TABLE items (id INTEGER PRIMARY KEY, payload VARCHAR)", CancellationToken.None);
                _ = await original.ExecuteSqlAsync($"INSERT INTO items VALUES (1, '{Secret}')", CancellationToken.None);
            }

            await using var database = await DatabaseFile.OpenCoreAsync(path, new(), (_, _, _) => throw failure, CancellationToken.None);
            using var listener = new MeterListener { InstrumentPublished = EnablePersistence };
            listener.SetMeasurementEventCallback<long>((instrument, _, tags, _) => Record(measurements, instrument, tags));
            listener.SetMeasurementEventCallback<double>((instrument, _, tags, _) => Record(measurements, instrument, tags));
            listener.Start();
            var thrown = await Assert.That(async () =>
            {
                if (checkpoint)
                {
                    await database.CheckpointAsync(CancellationToken.None);
                }
                else
                {
                    _ = await database.ExecuteSqlAsync($"INSERT INTO items VALUES (2, '{Secret}')", CancellationToken.None);
                }
            }).Throws<Exception>();
            await Assert.That(thrown).IsSameReferenceAs(failure);
        }
        finally
        {
            directory.Delete(true);
        }

        await AssertMeasurementsAsync(measurements, operation, kind);
    }

    /// <summary>Copies the instrument and tags before the measurement callback returns.</summary>
    /// <param name="measurements">Collected measurements.</param>
    /// <param name="instrument">Published instrument.</param>
    /// <param name="tags">Measurement tags.</param>
    private static void Record(List<(string Instrument, KeyValuePair<string, object?>[] Tags)> measurements, Instrument instrument, ReadOnlySpan<KeyValuePair<string, object?>> tags)
    {
        lock (measurements)
        {
            measurements.Add((instrument.Name, tags.ToArray()));
        }
    }

    /// <summary>Asserts bounded tags and the expected outcome and reason series.</summary>
    /// <param name="measurements">Captured counter measurements.</param>
    /// <param name="operation">Expected operation.</param>
    /// <param name="reason">Expected reason.</param>
    /// <returns>Assertion completion.</returns>
    private static async Task AssertMeasurementsAsync(List<(string Instrument, KeyValuePair<string, object?>[] Tags)> measurements, string operation, string reason)
    {
        var outcome = reason == Canceled ? Canceled : Failure;
        var expected = new HashSet<string>(StringComparer.Ordinal) { Duration, Failures, FailureReasons };
        foreach (var (instrument, tags) in measurements)
        {
            await Assert.That(expected.Remove(instrument)).IsTrue();
            var valid = instrument == FailureReasons ? Has(tags, operation, "reason", reason) : Has(tags, operation, "outcome", outcome);
            await Assert.That(valid).IsTrue();
        }

        await Assert.That(expected.Count).IsEqualTo(0);
    }

    /// <summary>Checks a two-tag measurement.</summary>
    /// <param name="tags">Measurement tags.</param>
    /// <param name="operation">Expected operation.</param>
    /// <param name="key">Second tag key.</param>
    /// <param name="value">Second tag value.</param>
    /// <returns>Whether tags match exactly.</returns>
    private static bool Has(KeyValuePair<string, object?>[] tags, string operation, string key, string value) =>
        tags.Length == 2
        && tags[0].Key == "operation" && (string?)tags[0].Value == operation
        && tags[1].Key == key && (string?)tags[1].Value == value;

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
