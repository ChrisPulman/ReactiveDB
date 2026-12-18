// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics.Metrics;

namespace ReactiveDB.Tests;

/// <summary>Tests query enumeration measurements.</summary>
public sealed class QueryMetricsTests
{
    /// <summary>Single-row query.</summary>
    private const string SelectOne = "SELECT 1";

    /// <summary>Row count instrument.</summary>
    private const string RowsName = "reactivedb.query.rows";

    /// <summary>Execution outcome instrument.</summary>
    private const string ExecutionsName = "reactivedb.query.executions";

    /// <summary>Completed enumeration outcome.</summary>
    private const string Success = "success";

    /// <summary>Failed enumeration outcome.</summary>
    private const string Failure = "failure";

    /// <summary>Checks that SQL literals, returned values and query errors cannot become diagnostic dimensions.</summary>
    /// <returns>Completion.</returns>
    [Test]
    [NotInParallel]
    public async Task QueryMeasurementsExcludeContent()
    {
        const string DurationName = "reactivedb.query.duration";
        const string SensitiveValue = "private-bound-row";
        var measurements = new List<(string Name, double Value, KeyValuePair<string, object?>[] Tags)>();
        using var listener = new MeterListener
        {
            InstrumentPublished = static (instrument, owner) =>
            {
                if (instrument.Meter.Name == "ReactiveDB.Query")
                {
                    owner.EnableMeasurementEvents(instrument);
                }
            },
        };
        listener.SetMeasurementEventCallback<long>((instrument, value, tags, _) => measurements.Add((instrument.Name, value, tags.ToArray())));
        listener.SetMeasurementEventCallback<double>((instrument, value, tags, _) => measurements.Add((instrument.Name, value, tags.ToArray())));
        listener.Start();
        var snapshot = new Database().Current;
        var bound = SqlParameters.Prepare("SELECT ? AS payload, 'private-sql-literal' AS literal").Bind(SensitiveValue);
        await foreach (var row in bound.Query(snapshot))
        {
            await Assert.That((string?)row["payload"]).IsEqualTo(SensitiveValue);
        }

        await Assert.That(async () =>
        {
            const string InvalidCast = "SELECT CAST(payload AS BIGINT) FROM (VALUES ('private-invalid-value')) AS data(payload)";
            await using var cursor = snapshot.QuerySql(InvalidCast, CancellationToken.None).GetAsyncEnumerator();
            _ = await cursor.MoveNextAsync();
        }).Throws<FormatException>();

        var expected = new HashSet<(string, object?)>
        {
            (DurationName, Success), (RowsName, Success), (ExecutionsName, Success),
            (DurationName, Failure), (RowsName, Failure), (ExecutionsName, Failure),
        };
        foreach (var (name, value, tags) in measurements)
        {
            await Assert.That(tags.Length).IsEqualTo(1);
            await Assert.That(tags[0].Key).IsEqualTo("outcome");
            await Assert.That(expected.Remove((name, tags[0].Value))).IsTrue();
            if (name == DurationName)
            {
                await Assert.That(value).IsGreaterThanOrEqualTo(0);
            }
            else
            {
                await Assert.That(value).IsEqualTo(name == RowsName && Equals(tags[0].Value, Failure) ? 0D : 1D);
            }
        }

        await Assert.That(expected.Count).IsEqualTo(0);
    }

    /// <summary>Checks execution starts on enumeration and records delivered rows.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Enumeration()
    {
        var active = new AsyncLocal<bool> { Value = true };
        var measurements = new System.Collections.Concurrent.ConcurrentBag<long>();
        using var listener = new MeterListener
        {
            InstrumentPublished = static (instrument, owner) =>
            {
                if (instrument.Meter.Name == "ReactiveDB.Query")
                {
                    owner.EnableMeasurementEvents(instrument);
                }
            },
        };
        listener.SetMeasurementEventCallback<long>((instrument, value, tags, state) =>
        {
            if (active.Value && instrument.Name == RowsName)
            {
                measurements.Add(value);
            }
        });
        listener.Start();
        var rows = new Database().Current.QuerySql(SelectOne, CancellationToken.None);
        await Assert.That(measurements.Count).IsEqualTo(0);
        await foreach (var row in rows)
        {
            await Assert.That(row.Count).IsEqualTo(1);
        }

        var found = false;
        foreach (var value in measurements)
        {
            found |= value == 1;
        }

        await Assert.That(found).IsTrue();
    }

    /// <summary>Checks early disposal and callback isolation.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task DisposalAndThrowingListener()
    {
        var metrics = new QueryMetrics("ReactiveDB.Query.Throwing.Test");
        using var listener = new MeterListener
        {
            InstrumentPublished = static (instrument, owner) =>
            {
                if (instrument.Meter.Name == "ReactiveDB.Query.Throwing.Test")
                {
                    owner.EnableMeasurementEvents(instrument);
                }
            },
        };
        listener.SetMeasurementEventCallback<double>(static (instrument, value, tags, state) => throw new InvalidOperationException("listener"));
        listener.Start();
        var source = new Database().Current.QuerySql(SelectOne, CancellationToken.None);
        await using var enumerator = metrics.Enumerate(source, CancellationToken.None).GetAsyncEnumerator();
        await Assert.That(await enumerator.MoveNextAsync()).IsTrue();
    }

    /// <summary>Checks errors and cancellation retain their original type.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Errors()
    {
        var metrics = new QueryMetrics("ReactiveDB.Query.Errors.Test");
        var outcomes = new System.Collections.Concurrent.ConcurrentBag<string>();
        using var listener = new MeterListener
        {
            InstrumentPublished = static (instrument, owner) =>
            {
                if (instrument.Meter.Name == "ReactiveDB.Query.Errors.Test")
                {
                    owner.EnableMeasurementEvents(instrument);
                }
            },
        };
        listener.SetMeasurementEventCallback<long>((instrument, value, tags, state) =>
        {
            if (instrument.Name == ExecutionsName)
            {
                foreach (var tag in tags)
                {
                    if (tag.Value is string outcome)
                    {
                        outcomes.Add(outcome);
                    }
                }
            }
        });
        listener.Start();
        await Assert.That(async () =>
        {
            await foreach (var row in metrics.Enumerate(Fail(false), CancellationToken.None))
            {
                _ = row;
            }
        }).Throws<InvalidOperationException>();
        await Assert.That(async () =>
        {
            await foreach (var row in metrics.Enumerate(Fail(true), CancellationToken.None))
            {
                _ = row;
            }
        }).Throws<OperationCanceledException>();
        var failure = false;
        var canceled = false;
        foreach (var outcome in outcomes)
        {
            failure |= outcome == "failure";
            canceled |= outcome == "canceled";
        }

        await Assert.That(failure).IsTrue();
        await Assert.That(canceled).IsTrue();
    }

    /// <summary>Checks exceptions raised during iterator cleanup.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task DisposalErrors()
    {
        await Assert.That(static async () =>
        {
            await using var rows = QueryMetrics.Observe(DisposalFail(false), CancellationToken.None).GetAsyncEnumerator();
            _ = await rows.MoveNextAsync();
        }).Throws<InvalidOperationException>();
        await Assert.That(static async () =>
        {
            await using var rows = QueryMetrics.Observe(DisposalFail(true), CancellationToken.None).GetAsyncEnumerator();
            _ = await rows.MoveNextAsync();
        }).Throws<OperationCanceledException>();
    }

    /// <summary>Checks failed instrument publication can recover in an isolated meter.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task PublicationRecovery()
    {
        const string meterName = "ReactiveDB.Query.Publication.Test";
        var metrics = new QueryMetrics(meterName);
        using (var failing = new MeterListener
        {
            InstrumentPublished = static (instrument, owner) =>
            {
                if (instrument.Meter.Name == meterName)
                {
                    throw new InvalidOperationException("publication");
                }
            },
        })
        {
            failing.Start();
            await Assert.That(metrics.IsEnabled).IsFalse();
            IReadOnlyDictionary<string, object?>[] input = [new Dictionary<string, object?>()];
            await foreach (var row in metrics.Enumerate(input.ToAsyncEnumerable(), CancellationToken.None))
            {
                await Assert.That(row.Count).IsEqualTo(0);
            }
        }

        using var recovered = new MeterListener { InstrumentPublished = EnableRecovered };
        recovered.Start();
        await Assert.That(metrics.IsEnabled).IsTrue();
    }

    /// <summary>Checks each instrument can independently enable enumeration measurements.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task IndependentInstruments()
    {
        foreach (var name in new[] { string.Empty, "reactivedb.query.duration", RowsName, ExecutionsName })
        {
            var meterName = $"ReactiveDB.Query.Enabled.{name}";
            var metrics = new QueryMetrics(meterName);
            using var listener = new MeterListener
            {
                InstrumentPublished = (instrument, owner) =>
                {
                    if (instrument.Meter.Name == meterName && instrument.Name == name)
                    {
                        owner.EnableMeasurementEvents(instrument);
                    }
                },
            };
            listener.Start();
            await Assert.That(metrics.IsEnabled).IsEqualTo(name.Length > 0);
        }
    }

    /// <summary>Checks enumeration waits for asynchronous source cleanup.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task AsynchronousCleanup()
    {
        var cleanup = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var rows = QueryMetrics.Observe(DelayedCleanup(cleanup.Task), CancellationToken.None).GetAsyncEnumerator();
        await Assert.That(await rows.MoveNextAsync()).IsTrue();
        var disposal = rows.DisposeAsync();
        await Assert.That(disposal.IsCompleted).IsFalse();
        cleanup.SetResult();
        await disposal;
    }

    /// <summary>Checks disposal before execution is harmless.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task UnstartedDisposal()
    {
        var source = new Database().Current.QuerySql(SelectOne, CancellationToken.None);
        var rows = QueryMetrics.Observe(source, CancellationToken.None).GetAsyncEnumerator();
        var disposal = rows.DisposeAsync();
        await Assert.That(disposal.IsCompleted).IsTrue();
        await disposal;
    }

    /// <summary>Checks asynchronous row production preserves suspension and completion.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task AsynchronousExecution()
    {
        var execution = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var rows = QueryMetrics.Observe(DelayedExecution(execution.Task), CancellationToken.None).GetAsyncEnumerator();
        var movement = rows.MoveNextAsync();
        await Assert.That(movement.IsCompleted).IsFalse();
        execution.SetResult();
        await Assert.That(await movement).IsTrue();
        await Assert.That(await rows.MoveNextAsync()).IsFalse();
    }

    /// <summary>Checks instrumentation rejects invalid inputs.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task InvalidArguments()
    {
        await Assert.That(static () => new QueryMetrics(null!)).Throws<ArgumentNullException>();
        await Assert.That(static () => new QueryMetrics(string.Empty)).Throws<ArgumentException>();
        var metrics = new QueryMetrics("ReactiveDB.Query.Arguments.Test");
        await Assert.That(async () =>
        {
            await foreach (var row in metrics.Enumerate(null!, CancellationToken.None))
            {
                _ = row;
            }
        }).Throws<ArgumentNullException>();
    }

    /// <summary>Checks query and consumer cancellation are preserved and linked when needed.</summary>
    /// <param name="cancelConsumer">Whether the consumer cancels the linked execution.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task CancellationTokens(bool cancelConsumer)
    {
        using var query = new CancellationTokenSource();
        using var consumer = new CancellationTokenSource();
        (CancellationToken Query, CancellationToken Consumer)[] cases =
        [
            (CancellationToken.None, CancellationToken.None),
            (query.Token, CancellationToken.None),
            (CancellationToken.None, consumer.Token),
            (query.Token, query.Token),
            (query.Token, consumer.Token),
        ];
        foreach (var item in cases)
        {
            await using var rows = QueryMetrics.Observe(TokenRows(CancellationToken.None), item.Query).GetAsyncEnumerator(item.Consumer);
            await Assert.That(await rows.MoveNextAsync()).IsTrue();
            var actual = (CancellationToken)rows.Current["token"]!;
            if (item.Query.CanBeCanceled && item.Consumer.CanBeCanceled && item.Query != item.Consumer)
            {
                await Assert.That(actual.CanBeCanceled).IsTrue();
                if (cancelConsumer)
                {
                    await consumer.CancelAsync().ConfigureAwait(false);
                }
                else
                {
                    await query.CancelAsync().ConfigureAwait(false);
                }

                await Assert.That(async () => await rows.MoveNextAsync()).Throws<OperationCanceledException>();
            }
            else
            {
                await Assert.That(actual).IsEqualTo(item.Query.CanBeCanceled ? item.Query : item.Consumer);
                await Assert.That(await rows.MoveNextAsync()).IsFalse();
                await Assert.That(await rows.MoveNextAsync()).IsFalse();
            }
        }
    }

    /// <summary>Checks cancellation registration is released if source enumerator creation fails.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task EnumeratorCreationErrors()
    {
        using var query = new CancellationTokenSource();
        using var consumer = new CancellationTokenSource();
        await Assert.That(static () => QueryMetrics.Observe(new FailingSource(), CancellationToken.None).GetAsyncEnumerator(CancellationToken.None))
            .Throws<InvalidOperationException>();
        await Assert.That(() => QueryMetrics.Observe(new FailingSource(), query.Token).GetAsyncEnumerator(consumer.Token)).Throws<InvalidOperationException>();
    }

    /// <summary>Checks early disposal reports partial rows and the disposed outcome.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task EarlyDisposalMeasurements()
    {
        var metrics = new QueryMetrics("ReactiveDB.Query.Disposal.Test");
        long count = -1;
        string? outcome = null;
        using var listener = new MeterListener
        {
            InstrumentPublished = static (instrument, owner) =>
            {
                if (instrument.Meter.Name == "ReactiveDB.Query.Disposal.Test")
                {
                    owner.EnableMeasurementEvents(instrument);
                }
            },
        };
        listener.SetMeasurementEventCallback<long>((instrument, value, tags, state) =>
        {
            if (instrument.Name == RowsName)
            {
                count = value;
            }
            else if (instrument.Name == ExecutionsName)
            {
                foreach (var tag in tags)
                {
                    if (tag.Key == "outcome")
                    {
                        outcome = tag.Value as string;
                    }
                }
            }
        });
        listener.Start();
        IReadOnlyDictionary<string, object?>[] input = [new Dictionary<string, object?>(), new Dictionary<string, object?>()];
        var rows = metrics.Enumerate(input.ToAsyncEnumerable(), CancellationToken.None).GetAsyncEnumerator(CancellationToken.None);
        await Assert.That(await rows.MoveNextAsync()).IsTrue();
        await rows.DisposeAsync();
        await Assert.That(count).IsEqualTo(1);
        await Assert.That(outcome).IsEqualTo("disposed");
    }

    /// <summary>Returns the cancellation token supplied by the observation.</summary>
    /// <param name="cancellationToken">Enumeration cancellation.</param>
    /// <returns>Token row.</returns>
    private static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> TokenRows(
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await Task.CompletedTask.ConfigureAwait(false);
        yield return new Dictionary<string, object?> { ["token"] = cancellationToken };
        cancellationToken.ThrowIfCancellationRequested();
    }

    /// <summary>Creates rows with externally controlled execution.</summary>
    /// <param name="execution">Execution gate.</param>
    /// <returns>Rows.</returns>
    private static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> DelayedExecution(Task execution)
    {
        await execution.ConfigureAwait(false);
        yield return new Dictionary<string, object?>();
    }

    /// <summary>Creates rows whose cleanup is externally controlled.</summary>
    /// <param name="cleanup">Cleanup gate.</param>
    /// <returns>Rows.</returns>
    private static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> DelayedCleanup(Task cleanup)
    {
        await Task.CompletedTask.ConfigureAwait(false);
        try
        {
            yield return new Dictionary<string, object?>();
        }
        finally
        {
            await cleanup.ConfigureAwait(false);
        }
    }

    /// <summary>Creates failing cleanup.</summary>
    /// <param name="canceled">Whether to cancel cleanup.</param>
    /// <returns>Rows with failing cleanup.</returns>
    private static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> DisposalFail(bool canceled)
    {
        await Task.CompletedTask.ConfigureAwait(false);
        try
        {
            yield return new Dictionary<string, object?>();
        }
        finally
        {
            ThrowCleanup(canceled);
        }
    }

    /// <summary>Creates failing row execution.</summary>
    /// <param name="canceled">Whether to cancel.</param>
    /// <returns>Failing rows.</returns>
    /// <exception cref="OperationCanceledException">Requested cancellation.</exception>
    /// <exception cref="InvalidOperationException">Requested execution failure.</exception>
    private static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> Fail(bool canceled)
    {
        await Task.CompletedTask.ConfigureAwait(false);
        yield return new Dictionary<string, object?>();
        if (canceled)
        {
            throw new OperationCanceledException();
        }

        throw new InvalidOperationException();
    }

    /// <summary>Raises the requested cleanup error.</summary>
    /// <param name="canceled">Whether to cancel.</param>
    /// <exception cref="OperationCanceledException">Requested cancellation.</exception>
    /// <exception cref="InvalidOperationException">Requested cleanup failure.</exception>
    private static void ThrowCleanup(bool canceled)
    {
        if (canceled)
        {
            throw new OperationCanceledException();
        }

        throw new InvalidOperationException();
    }

    /// <summary>Enables the isolated recovery meter.</summary>
    /// <param name="instrument">Published instrument.</param>
    /// <param name="listener">Owning listener.</param>
    private static void EnableRecovered(Instrument instrument, MeterListener listener)
    {
        if (instrument.Meter.Name == "ReactiveDB.Query.Publication.Test")
        {
            listener.EnableMeasurementEvents(instrument);
        }
    }

    /// <summary>Fails before an enumerator can be returned.</summary>
    private sealed class FailingSource : IAsyncEnumerable<IReadOnlyDictionary<string, object?>>
    {
        /// <summary>Raises the expected creation error.</summary>
        /// <param name="cancellationToken">Enumeration cancellation.</param>
        /// <returns>No enumerator.</returns>
        /// <exception cref="InvalidOperationException">Expected creation error.</exception>
        public IAsyncEnumerator<IReadOnlyDictionary<string, object?>> GetAsyncEnumerator(CancellationToken cancellationToken) =>
            throw new InvalidOperationException();
    }
}
