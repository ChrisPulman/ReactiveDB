// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Net.Sockets;
using System.Runtime.CompilerServices;
using System.Text.Json;

namespace ReactiveDB.TwoComputers;

/// <summary>Measures real peer traffic using elapsed time on the checker.</summary>
internal static class MeasurementCase
{
    /// <summary>Minimum sample count for each metric.</summary>
    private const int Samples = 200;

    /// <summary>Number of middle observations used for the even-sample median.</summary>
    private const int MiddlePair = 2;

    /// <summary>Separate sessions for the query and reactive workloads.</summary>
    private const int WorkloadConnections = 2;

    /// <summary>Quantile used for the nearest-rank tail estimate.</summary>
    private const double TailQuantile = 0.95;

    /// <summary>Fixed named read operation.</summary>
    private const string Query = "measure.read";

    /// <summary>Fixed named write operation.</summary>
    private const string Increment = "measure.increment";

    /// <summary>Budget for handshakes, requests and the 200 second arrival sample.</summary>
    private static readonly TimeSpan CaseTimeout = TimeSpan.FromMinutes(8);

    /// <summary>Registers the benchmark as one acceptance case.</summary>
    /// <param name="cases">Acceptance case list.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void Register(List<AcceptanceCase> cases) => cases.Add(new("09-link-measurements", HostAsync, CheckAsync, CaseTimeout));

    /// <summary>Hosts the fixed query and counter mutation used in measurements.</summary>
    /// <param name="context">Case resources and coordination channel.</param>
    /// <param name="token">Operation deadline and cancellation.</param>
    /// <returns>The host outcome.</returns>
    /// <exception cref="InvalidOperationException">The checker did not open all expected connections.</exception>
    private static async Task<string> HostAsync(CaseContext context, CancellationToken token)
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE measurements (id INTEGER PRIMARY KEY, value INTEGER)", token).ConfigureAwait(false);
        _ = await database.ExecuteSqlAsync("INSERT INTO measurements VALUES (1, 0)", token).ConfigureAwait(false);
        var endpoint = new DatabaseLinkServer(
            database,
            new Dictionary<string, string>(StringComparer.Ordinal) { [Query] = "SELECT value FROM measurements WHERE id = 1" },
            new Dictionary<string, string>(StringComparer.Ordinal) { [Increment] = "UPDATE measurements SET value = value + 1 WHERE id = 1" },
            (fingerprint, name, _) => ValueTask.FromResult(
                string.Equals(fingerprint, context.PeerClientFingerprint, StringComparison.Ordinal) && name is Query or Increment),
            [Query]);
        var listener = new TcpListener(context.BindAddress, context.Port);
        listener.Start();
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(token);
        var serving = ServeAsync(listener, context, endpoint, stop.Token);
        int accepted;

        try
        {
            await context.Control.SendAsync("ready", token).ConfigureAwait(false);
            _ = await context.Control.ReceiveAsync<string>(token).ConfigureAwait(false);
        }
        finally
        {
            await stop.CancelAsync().ConfigureAwait(false);
            try
            {
                accepted = await serving.ConfigureAwait(false);
            }
            finally
            {
                listener.Dispose();
            }
        }

        if (accepted != Samples + WorkloadConnections)
        {
            throw new InvalidOperationException($"Expected {Samples} handshake sockets plus query and reactive sockets, accepted {accepted}.");
        }

        context.Measurements["acceptedConnections"] = accepted;
        return $"Accepted {accepted} authenticated V1 and reactive connections for the measurements.";
    }

    /// <summary>Accepts benchmark sessions until the case is canceled.</summary>
    /// <param name="listener">TCP listener for the case.</param>
    /// <param name="context">Case resources and coordination channel.</param>
    /// <param name="endpoint">Database link endpoint.</param>
    /// <param name="token">Operation deadline and cancellation.</param>
    /// <returns>The number of accepted sessions.</returns>
    private static async Task<int> ServeAsync(TcpListener listener, CaseContext context, DatabaseLinkServer endpoint, CancellationToken token)
    {
        var sessions = new List<Task>();

        try
        {
            while (!token.IsCancellationRequested)
            {
                var socket = await listener.AcceptTcpClientAsync(token).ConfigureAwait(false);
                sessions.Add(ServeOneAsync(socket, context, endpoint, token));
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
        }
        finally
        {
            await Task.WhenAll(sessions).ConfigureAwait(false);
        }

        return sessions.Count;
    }

    /// <summary>Serves one authenticated benchmark connection and releases its socket.</summary>
    /// <param name="socket">Connected TCP client.</param>
    /// <param name="context">Case resources and coordination channel.</param>
    /// <param name="endpoint">Database link endpoint.</param>
    /// <param name="token">Operation deadline and cancellation.</param>
    /// <returns>A task that completes when the session ends.</returns>
    private static async Task ServeOneAsync(TcpClient socket, CaseContext context, DatabaseLinkServer endpoint, CancellationToken token)
    {
        using (socket)
        {
            socket.NoDelay = true;

            try
            {
                await endpoint.ServeAsync(socket.GetStream(), context.ServerCertificate, [context.PeerClientCertificate], context.RevocationMode, token)
                    .ConfigureAwait(false);
            }
            catch (EndOfStreamException)
            {
                // V1 connections end after the checker closes each sample socket.
            }
            catch (IOException error) when (error.InnerException is SocketException { SocketErrorCode: SocketError.ConnectionReset or SocketError.ConnectionAborted })
            {
                // Handshake-only samples close without sending a V1 request. Windows may report that close as a reset.
            }
            catch (IOException) when (token.IsCancellationRequested)
            {
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
            }
        }
    }

    /// <summary>Collects handshake, query, watch round trip, and throughput samples.</summary>
    /// <param name="context">Case resources and coordination channel.</param>
    /// <param name="token">Operation deadline and cancellation.</param>
    /// <returns>The checker outcome.</returns>
    /// <exception cref="InvalidDataException">The benchmark listener reported invalid readiness evidence.</exception>
    /// <exception cref="InvalidOperationException">A command failed to advance the measured state.</exception>
    private static async Task<string> CheckAsync(CaseContext context, CancellationToken token)
    {
        if (await context.Control.ReceiveAsync<string>(token).ConfigureAwait(false) != "ready")
        {
            throw new InvalidDataException("Benchmark listener did not report readiness.");
        }

        var connects = new double[Samples];
        for (var index = 0; index < Samples; index++)
        {
            var start = Stopwatch.GetTimestamp();
            await using var connection = await LinkCases.Connect(context, false, token).ConfigureAwait(false);
            connects[index] = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        }

        Summarize(context, "connectMs", connects);
        var queries = new double[Samples];
        await using (var connection = await LinkCases.Connect(context, false, token).ConfigureAwait(false))
        {
            for (var index = 0; index < Samples; index++)
            {
                var start = Stopwatch.GetTimestamp();
                var rows = await connection.ExecuteAsync(Query, token).ConfigureAwait(false);
                queries[index] = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
                CheckValue(rows, 0);
            }
        }

        Summarize(context, "queryMs", queries);
        await using var reactive = await LinkCases.Connect(context, true, token).ConfigureAwait(false);
        using var watchStop = CancellationTokenSource.CreateLinkedTokenSource(token);
        await using var watch = reactive.WatchQueryAsync(Query, watchStop.Token).GetAsyncEnumerator(watchStop.Token);
        var snapshot = await NextAsync(watch).ConfigureAwait(false);
        CheckObservation(snapshot, 0);
        var delivery = new double[Samples];

        for (var index = 0; index < Samples; index++)
        {
            var start = Stopwatch.GetTimestamp();
            var command = reactive.ExecuteAsync(Increment, token);
            var update = await NextAsync(watch).ConfigureAwait(false);
            delivery[index] = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            CheckObservation(update, index + 1);
            if (update.Version <= snapshot.Version || !(await command.ConfigureAwait(false)).AsSpan().SequenceEqual("1"u8))
            {
                throw new InvalidOperationException("Expected one changed row and an advancing delivery version.");
            }

            snapshot = update;
        }

        Summarize(context, "commitRoundTripMs", delivery);
        await MeasureThroughputAsync(context, reactive, watch, snapshot.Version, watchStop).ConfigureAwait(false);
        await context.Control.SendAsync("done", token).ConfigureAwait(false);
        return $"{Samples} samples for each elapsed-time metric and {Samples} one-second watcher windows.";
    }

    /// <summary>Counts the committed snapshots received in 200 one-second windows.</summary>
    /// <param name="context">Case resources and coordination channel.</param>
    /// <param name="link">Authenticated reactive client.</param>
    /// <param name="watch">Reactive watch enumerator.</param>
    /// <param name="version">Most recently observed commit version.</param>
    /// <param name="stop">Cancellation for the operation.</param>
    /// <returns>A task that completes after collecting the samples.</returns>
    /// <exception cref="InvalidOperationException">The throughput stream did not deliver an advancing stream.</exception>
    private static async Task MeasureThroughputAsync(
        CaseContext context,
        DatabaseLinkClient link,
        IAsyncEnumerator<QueryObservation> watch,
        long version,
        CancellationTokenSource stop)
    {
        var token = stop.Token;
        var deliveries = 0;
        var received = ReadAsync();
        var writing = WriteAsync(link, token);
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1));
        var windows = new double[Samples];

        try
        {
            for (var index = 0; index < windows.Length; index++)
            {
                var next = timer.WaitForNextTickAsync(token).AsTask();
                if (await Task.WhenAny(next, received, writing).ConfigureAwait(false) != next || !await next.ConfigureAwait(false))
                {
                    await Task.WhenAny(received, writing).Unwrap().ConfigureAwait(false);
                    throw new InvalidOperationException("The measurement stream ended during a throughput window.");
                }

                windows[index] = Interlocked.Exchange(ref deliveries, 0);
            }
        }
        finally
        {
            await stop.CancelAsync().ConfigureAwait(false);

            try
            {
                await Task.WhenAll(received, writing).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
            }
        }

        if (!Array.Exists(windows, static value => value > 0))
        {
            throw new InvalidOperationException("The watcher received no commits during the throughput measurement.");
        }

        Summarize(context, "watcherCommitsPerSecond", windows);

        async Task ReadAsync()
        {
            while (!token.IsCancellationRequested)
            {
                var update = await NextAsync(watch).ConfigureAwait(false);
                if (update.Version <= version)
                {
                    throw new InvalidOperationException("Throughput watcher received a nonadvancing version.");
                }

                version = update.Version;
                _ = Interlocked.Increment(ref deliveries);
            }
        }
    }

    /// <summary>Issues counter mutations until the throughput sample ends.</summary>
    /// <param name="link">Authenticated reactive link.</param>
    /// <param name="token">Measurement cancellation token.</param>
    /// <returns>A task that completes when writes stop.</returns>
    /// <exception cref="InvalidOperationException">A mutation did not change exactly one row.</exception>
    private static async Task WriteAsync(DatabaseLinkClient link, CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            var affected = await link.ExecuteAsync(Increment, token).ConfigureAwait(false);
            if (!affected.AsSpan().SequenceEqual("1"u8))
            {
                throw new InvalidOperationException("A throughput command did not affect one row.");
            }
        }
    }

    /// <summary>Reads the next observation and requires the watch to remain open.</summary>
    /// <param name="watch">Reactive watch enumerator.</param>
    /// <returns>The next observation.</returns>
    /// <exception cref="EndOfStreamException">The measurement watch ended.</exception>
    private static async Task<QueryObservation> NextAsync(IAsyncEnumerator<QueryObservation> watch) =>
        await watch.MoveNextAsync().ConfigureAwait(false)
            ? watch.Current
            : throw new EndOfStreamException("The measurement watch ended.");

    /// <summary>Checks the counter returned by a V1 query.</summary>
    /// <param name="rows">JSON query result.</param>
    /// <param name="value">Value being processed.</param>
    /// <exception cref="InvalidOperationException">The counter did not have the expected value.</exception>
    private static void CheckValue(ReadOnlyMemory<byte> rows, long value)
    {
        using var json = JsonDocument.Parse(rows);
        if (json.RootElement.GetArrayLength() != 1 || json.RootElement[0].GetProperty(nameof(value)).GetInt64() != value)
        {
            throw new InvalidOperationException($"The measurement query did not return the expected value {value}.");
        }
    }

    /// <summary>Checks the counter returned by a reactive watch.</summary>
    /// <param name="observation">Reactive query snapshot.</param>
    /// <param name="value">Value being processed.</param>
    /// <exception cref="InvalidOperationException">The counter did not have the expected value.</exception>
    private static void CheckObservation(QueryObservation observation, long value)
    {
        if (observation.Rows.Length != 1 || !observation.Rows[0].TryGetValue(nameof(value), out var actual)
            || actual is not long reading || reading != value)
        {
            throw new InvalidOperationException($"The measurement watch did not return the expected value {value}.");
        }
    }

    /// <summary>Records the sample count, median and nearest-rank 95th percentile.</summary>
    /// <param name="context">Case resources and coordination channel.</param>
    /// <param name="name">Measurement name.</param>
    /// <param name="samples">Collected observations.</param>
    private static void Summarize(CaseContext context, string name, double[] samples)
    {
        Array.Sort(samples);
        var middle = samples.Length / MiddlePair;
        context.Measurements[$"{name}.samples"] = samples.Length;
        context.Measurements[$"{name}.median"] = (samples[middle - 1] + samples[middle]) / MiddlePair;
        context.Measurements[$"{name}.p95"] = samples[(int)Math.Ceiling(samples.Length * TailQuantile) - 1];
    }
}
