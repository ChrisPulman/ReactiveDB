// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks cancellation of HTTP object probing and range reads.</summary>
public sealed class HttpObjectCancellationTests
{
    /// <summary>Maximum trusted object size.</summary>
    private const long MaximumBytes = 100;

    /// <summary>Number of bytes requested by the range test.</summary>
    private const int ReadLength = 2;

    /// <summary>Request number of the first post-probe range.</summary>
    private const int RangeRequest = 2;

    /// <summary>Maximum time to reach a gated request.</summary>
    private const int TimeoutSeconds = TestHangGuard.Seconds;

    /// <summary>Full-object response payload.</summary>
    private static readonly byte[] BufferedPayload = [1, 2, 3, 4];

    /// <summary>Rejects a pre-canceled probe without sending a request.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task PreCanceledProbeDoesNotSend()
    {
        using var handler = new BlockingHandler(1);
        using var client = HttpFixture.Client(handler);
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        await Assert.That(async () => await HttpObject.OpenAsync(client, HttpFixture.Address, MaximumBytes, cancellation.Token))
            .Throws<OperationCanceledException>();
        await Assert.That(handler.Requests).IsEqualTo(0);
    }

    /// <summary>Cancels a probe after its request has reached the handler.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CancellationDuringProbe()
    {
        using var handler = new BlockingHandler(1);
        using var client = HttpFixture.Client(handler);
        using var cancellation = new CancellationTokenSource();
        await CancelProbeAsync(handler, client, cancellation);
    }

    /// <summary>Does not issue a range request when the caller token is already canceled.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task PreCanceledRangeDoesNotSend()
    {
        using var handler = new BlockingHandler(RangeRequest);
        using var client = HttpFixture.Client(handler);
        var remote = await HttpObject.OpenAsync(client, HttpFixture.Address, MaximumBytes, CancellationToken.None);
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        var destination = new byte[ReadLength];
        await Assert.That(async () => await remote.ReadAsync(0, destination, cancellation.Token)).Throws<OperationCanceledException>();
        await Assert.That(handler.Requests).IsEqualTo(1);
    }

    /// <summary>Cancels an in-flight range request without translating caller cancellation.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CancellationDuringRange()
    {
        using var handler = new BlockingHandler(RangeRequest);
        using var client = HttpFixture.Client(handler);
        var remote = await HttpObject.OpenAsync(client, HttpFixture.Address, MaximumBytes, CancellationToken.None);
        using var cancellation = new CancellationTokenSource();
        var pending = remote.ReadAsync(0, new byte[ReadLength], cancellation.Token).AsTask();
        try
        {
            await handler.Started.Task.WaitAsync(TimeSpan.FromSeconds(TimeoutSeconds));
            await cancellation.CancelAsync();
            await Assert.That(async () => await pending).Throws<OperationCanceledException>();
            await Assert.That(handler.Requests).IsEqualTo(RangeRequest);
        }
        finally
        {
            await cancellation.CancelAsync();
            try
            {
                _ = await pending;
            }
            catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
            {
                // The assertion above verifies the expected caller cancellation.
            }
        }
    }

    /// <summary>A pre-canceled buffered read fails without a second request or modifying its destination.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task PreCanceledBufferedReadDoesNotSend()
    {
        var requests = 0;
        using var client = HttpFixture.Client(_ =>
        {
            requests++;
            return HttpFixture.Full(BufferedPayload);
        });
        var remote = await HttpObject.OpenAsync(client, HttpFixture.Address, MaximumBytes, CancellationToken.None);
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        var destination = new byte[ReadLength];
        await Assert.That(async () => await remote.ReadAsync(0, destination, cancellation.Token)).Throws<OperationCanceledException>();
        await Assert.That(requests).IsEqualTo(1);
        await Assert.That(destination[0]).IsEqualTo((byte)0);
        await Assert.That(destination[1]).IsEqualTo((byte)0);
    }

    /// <summary>Waits for both the request and its cancellation inside the fixture lifetime.</summary>
    /// <param name="handler">Gated handler.</param>
    /// <param name="client">Scoped client.</param>
    /// <param name="cancellation">Probe cancellation.</param>
    /// <returns>Test completion.</returns>
    private static async Task CancelProbeAsync(BlockingHandler handler, HttpClient client, CancellationTokenSource cancellation)
    {
        var pending = HttpObject.OpenAsync(client, HttpFixture.Address, MaximumBytes, cancellation.Token);
        try
        {
            await handler.Started.Task.WaitAsync(TimeSpan.FromSeconds(TimeoutSeconds));
            await cancellation.CancelAsync();
            await Assert.That(async () => await pending).Throws<OperationCanceledException>();
            await Assert.That(handler.Requests).IsEqualTo(1);
        }
        finally
        {
            await cancellation.CancelAsync();
            try
            {
                _ = await pending;
            }
            catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
            {
                // The assertion above verifies the expected caller cancellation.
            }
        }
    }

    /// <summary>A handler that suspends a specified request until caller cancellation.</summary>
    /// <param name="blockAt">One-based request number to suspend.</param>
    private sealed class BlockingHandler(int blockAt) : HttpMessageHandler
    {
        /// <summary>Object size returned by the partial probe.</summary>
        private const int ObjectLength = 4;

        /// <summary>Gate intentionally left incomplete until cancellation.</summary>
        private readonly TaskCompletionSource<bool> _gate = new(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <summary>Number of requests received.</summary>
        private int _requests;

        /// <summary>Gets the request-start signal.</summary>
        internal TaskCompletionSource<bool> Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <summary>Gets the number of requests received.</summary>
        internal int Requests => Volatile.Read(ref _requests);

        /// <inheritdoc/>
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (Interlocked.Increment(ref _requests) != blockAt)
            {
                return Task.FromResult(HttpFixture.Partial(0, ObjectLength, [1]));
            }

            _ = Started.TrySetResult(true);
            return WaitAsync(cancellationToken);
        }

        /// <summary>Waits for cancellation of the suspended request.</summary>
        /// <param name="token">Request cancellation.</param>
        /// <returns>A response if the gate is released.</returns>
        private async Task<HttpResponseMessage> WaitAsync(CancellationToken token)
        {
            await _gate.Task.WaitAsync(token);
            return HttpFixture.Partial(0, ObjectLength, [1]);
        }
    }
}
