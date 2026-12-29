// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;

namespace ReactiveDB.Tests;

/// <summary>Exercises client response routing against a controlled duplex peer.</summary>
public sealed class DatabaseLinkClientTests
{
    /// <summary>Bounded transport test deadline.</summary>
    private const int TimeoutSeconds = TestHangGuard.Seconds;

    /// <summary>Initial committed result version.</summary>
    private const long SnapshotVersion = 7;

    /// <summary>Replacement committed result version.</summary>
    private const long UpdateVersion = 8;

    /// <summary>Scalar fixture integer.</summary>
    private const long ScalarInteger = 42;

    /// <summary>Scalar fixture decimal.</summary>
    private const decimal ScalarDecimal = 1.25M;

    /// <summary>A response with an undefined sequential status.</summary>
    private static readonly byte[] InvalidSequentialResponse = [0x02];

    /// <summary>Reports an invalid sequential status as an uncertain result and closes the connection.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task InvalidSequentialStatusFaultsConnectionWithUncertainOutcome()
    {
        using var timeout = Deadline();
        await using var peer = await Peer.CreateAsync(timeout.Token);
        await using var client = DatabaseLinkClient.OpenSequential(peer.ClientStream);
        var pending = client.ExecuteAsync("write", timeout.Token);
        _ = await DatabaseLinkFrame.ReadAsync(peer.ServerStream, DatabaseLinkFrame.MaximumRequestLength, timeout.Token);
        await DatabaseLinkFrame.WriteAsync(peer.ServerStream, InvalidSequentialResponse, timeout.Token);
        var error = await Assert.That(async () => await pending).Throws<InvalidDataException>();
        await Assert.That(error!.Message).Contains("The operation may have completed on the server.");
        await Assert.That(await peer.ServerStream.ReadAsync(new byte[1], timeout.Token)).IsEqualTo(0);
    }

    /// <summary>Repeated disposal preserves the original transport disposal failure.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task DisposalSharesTransportFailure()
    {
        var cause = new IOException("Transport disposal failed.");
        var client = DatabaseLinkClient.OpenSequential(new FailingDisposalStream(cause));
        var first = await Assert.That(async () => await client.DisposeAsync()).Throws<IOException>();
        var second = await Assert.That(async () => await client.DisposeAsync()).Throws<IOException>();
        await Assert.That(ReferenceEquals(first, cause)).IsTrue();
        await Assert.That(ReferenceEquals(second, cause)).IsTrue();
    }

    /// <summary>Checks every unsupported handshake shape disposes its owned connection.</summary>
    /// <param name="response">Acknowledgement bytes represented as hexadecimal.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("00")]
    [Arguments("0002")]
    [Arguments("0101")]
    [Arguments("000100")]
    public async Task RejectsMalformedAcknowledgement(string response)
    {
        using var timeout = Deadline();
        await using var peer = await Peer.CreateAsync(timeout.Token);
        var opening = DatabaseLinkClient.OpenReactiveAsync(peer.ClientStream, timeout.Token);
        _ = await DatabaseLinkFrame.ReadAsync(peer.ServerStream, DatabaseLinkFrame.MaximumRequestLength, timeout.Token);
        await DatabaseLinkFrame.WriteAsync(peer.ServerStream, Convert.FromHexString(response), timeout.Token);
        await Assert.That(async () => await opening).Throws<NotSupportedException>();
        var buffer = new byte[1];
        await Assert.That(await peer.ServerStream.ReadAsync(buffer, timeout.Token)).IsEqualTo(0);
    }

    /// <summary>Checks terminal replies are correlated to the correct pending command.</summary>
    /// <param name="kindCode">Terminal response code.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments((byte)DatabaseLinkKind.Denied)]
    [Arguments((byte)DatabaseLinkKind.Error)]
    public async Task RoutesCommandFailures(byte kindCode)
    {
        var kind = (DatabaseLinkKind)kindCode;
        using var timeout = Deadline();
        await using var peer = await Peer.CreateAsync(timeout.Token);
        await using var client = await peer.OpenAsync(timeout.Token);
        var rejected = client.ExecuteAsync("rejected", timeout.Token);
        var accepted = client.ExecuteAsync("accepted", timeout.Token);
        var first = await DatabaseLinkWire.ReadAsync(peer.ServerStream, true, timeout.Token);
        var second = await DatabaseLinkWire.ReadAsync(peer.ServerStream, true, timeout.Token);
        await DatabaseLinkWire.WriteAsync(peer.ServerStream, DatabaseLinkKind.Result, second.Id, 0, "ok"u8.ToArray(), timeout.Token);
        await DatabaseLinkWire.WriteAsync(peer.ServerStream, kind, first.Id, 0, ReadOnlyMemory<byte>.Empty, timeout.Token);
        await Assert.That(Encoding.ASCII.GetString(await accepted)).IsEqualTo("ok");
        if (kind == DatabaseLinkKind.Denied)
        {
            await Assert.That(async () => await rejected).Throws<UnauthorizedAccessException>();
        }
        else
        {
            await Assert.That(async () => await rejected).Throws<InvalidOperationException>();
        }
    }

    /// <summary>Checks scalar materialization and replacement snapshots preserve committed versions.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task MaterializesScalarRowsAndReplacementResults()
    {
        using var timeout = Deadline();
        await using var peer = await Peer.CreateAsync(timeout.Token);
        await using var client = await peer.OpenAsync(timeout.Token);
        await using var watch = client.WatchQueryAsync("rows", timeout.Token).GetAsyncEnumerator(timeout.Token);
        var pending = watch.MoveNextAsync().AsTask();
        var request = await DatabaseLinkWire.ReadAsync(peer.ServerStream, true, timeout.Token);
        var payload = "[{\"nil\":null,\"yes\":true,\"no\":false,\"text\":\"value\",\"integer\":42,\"decimal\":1.25,\"large\":1e100,\"array\":[1]}]"u8.ToArray();
        await DatabaseLinkWire.WriteAsync(peer.ServerStream, DatabaseLinkKind.Snapshot, request.Id, SnapshotVersion, payload, timeout.Token);
        await Assert.That(await pending).IsTrue();
        await Assert.That(watch.Current.Version).IsEqualTo(SnapshotVersion);
        var row = watch.Current.Rows[0];
        await Assert.That(row["nil"]).IsNull();
        await Assert.That((bool)row["yes"]!).IsTrue();
        await Assert.That((bool)row["no"]!).IsFalse();
        await Assert.That(row["text"]).IsEqualTo("value");
        await Assert.That(row["integer"]).IsEqualTo(ScalarInteger);
        await Assert.That(row["decimal"]).IsEqualTo(ScalarDecimal);
        await Assert.That(row["large"]).IsTypeOf<double>();
        await Assert.That(((JsonElement)row["array"]!).GetArrayLength()).IsEqualTo(1);
        await DatabaseLinkWire.WriteAsync(peer.ServerStream, DatabaseLinkKind.Update, request.Id, UpdateVersion, "[]"u8.ToArray(), timeout.Token);
        await Assert.That(await watch.MoveNextAsync()).IsTrue();
        await Assert.That(watch.Current.Version).IsEqualTo(UpdateVersion);
        await Assert.That(watch.Current.Rows.Length).IsEqualTo(0);
        await DatabaseLinkWire.WriteAsync(peer.ServerStream, DatabaseLinkKind.Completed, request.Id, 0, ReadOnlyMemory<byte>.Empty, timeout.Token);
        await Assert.That(await watch.MoveNextAsync()).IsFalse();
    }

    /// <summary>Checks terminal subscription errors reach the enumerator.</summary>
    /// <param name="kindCode">Terminal response code.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments((byte)DatabaseLinkKind.Denied)]
    [Arguments((byte)DatabaseLinkKind.Error)]
    public async Task RoutesSubscriptionFailures(byte kindCode)
    {
        var kind = (DatabaseLinkKind)kindCode;
        using var timeout = Deadline();
        await using var peer = await Peer.CreateAsync(timeout.Token);
        await using var client = await peer.OpenAsync(timeout.Token);
        await using var watch = client.WatchQueryAsync("rows", timeout.Token).GetAsyncEnumerator(timeout.Token);
        var pending = watch.MoveNextAsync().AsTask();
        var request = await DatabaseLinkWire.ReadAsync(peer.ServerStream, true, timeout.Token);
        await DatabaseLinkWire.WriteAsync(peer.ServerStream, kind, request.Id, 0, ReadOnlyMemory<byte>.Empty, timeout.Token);
        if (kind == DatabaseLinkKind.Denied)
        {
            await Assert.That(async () => await pending).Throws<UnauthorizedAccessException>();
        }
        else
        {
            await Assert.That(async () => await pending).Throws<InvalidOperationException>();
        }
    }

    /// <summary>Checks invalid JSON faults the connection and its waiting subscription.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task InvalidObservationFaultsConnection()
    {
        using var timeout = Deadline();
        await using var peer = await Peer.CreateAsync(timeout.Token);
        await using var client = await peer.OpenAsync(timeout.Token);
        await using var watch = client.WatchQueryAsync("rows", timeout.Token).GetAsyncEnumerator(timeout.Token);
        var pending = watch.MoveNextAsync().AsTask();
        var request = await DatabaseLinkWire.ReadAsync(peer.ServerStream, true, timeout.Token);
        await DatabaseLinkWire.WriteAsync(peer.ServerStream, DatabaseLinkKind.Snapshot, request.Id, SnapshotVersion, "{"u8.ToArray(), timeout.Token);
        await Assert.That(async () => await client.Completion).Throws<JsonException>();
        await Assert.That(async () => await pending).Throws<JsonException>();
    }

    /// <summary>Checks disconnect faults pending commands and reports connection completion.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task DisconnectReleasesPendingCommands()
    {
        using var timeout = Deadline();
        await using var peer = await Peer.CreateAsync(timeout.Token);
        await using var client = await peer.OpenAsync(timeout.Token);
        var pending = client.ExecuteAsync("pending", timeout.Token);
        _ = await DatabaseLinkWire.ReadAsync(peer.ServerStream, true, timeout.Token);
        await peer.ServerStream.DisposeAsync();
        await Assert.That(async () => await pending).Throws<EndOfStreamException>();
        await Assert.That(async () => await client.Completion).Throws<EndOfStreamException>();
    }

    /// <summary>Checks local disposal wakes pending operations and can be repeated.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task DisposalIsIdempotentAndReleasesPendingWork()
    {
        using var timeout = Deadline();
        await using var peer = await Peer.CreateAsync(timeout.Token);
        var client = await peer.OpenAsync(timeout.Token);
        var pending = client.ExecuteAsync("pending", timeout.Token);
        _ = await DatabaseLinkWire.ReadAsync(peer.ServerStream, true, timeout.Token);
        await client.DisposeAsync();
        await client.DisposeAsync();
        await Assert.That(async () => await pending).Throws<ObjectDisposedException>();
        await Assert.That(client.Completion.IsCompletedSuccessfully).IsTrue();
    }

    /// <summary>Checks canceling one watch sends unsubscribe while control replies preserve command routing.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task CancellationUnsubscribesWithoutClosingConnection()
    {
        using var timeout = Deadline();
        using var subscription = new CancellationTokenSource();
        await using var peer = await Peer.CreateAsync(timeout.Token);
        await using var client = await peer.OpenAsync(timeout.Token);
        await using var watch = client.WatchQueryAsync("rows", subscription.Token).GetAsyncEnumerator(subscription.Token);
        var pending = watch.MoveNextAsync().AsTask();
        var request = await DatabaseLinkWire.ReadAsync(peer.ServerStream, true, timeout.Token);
        await subscription.CancelAsync();
        await Assert.That(async () => await pending).Throws<OperationCanceledException>();
        var unsubscribe = await DatabaseLinkWire.ReadAsync(peer.ServerStream, true, timeout.Token);
        await Assert.That(unsubscribe.Kind).IsEqualTo(DatabaseLinkKind.Unsubscribe);
        await Assert.That(unsubscribe.Id).IsEqualTo(request.Id);
        await DatabaseLinkWire.WriteAsync(peer.ServerStream, DatabaseLinkKind.Pong, 0, 0, ReadOnlyMemory<byte>.Empty, timeout.Token);
        await DatabaseLinkWire.WriteAsync(peer.ServerStream, DatabaseLinkKind.Completed, request.Id, 0, ReadOnlyMemory<byte>.Empty, timeout.Token);
        await DatabaseLinkWire.WriteAsync(peer.ServerStream, DatabaseLinkKind.Update, request.Id, SnapshotVersion, "[]"u8.ToArray(), timeout.Token);
        var command = client.ExecuteAsync("valid", timeout.Token);
        var operation = await DatabaseLinkWire.ReadAsync(peer.ServerStream, true, timeout.Token);
        await DatabaseLinkWire.WriteAsync(peer.ServerStream, DatabaseLinkKind.Result, operation.Id, 0, "ok"u8.ToArray(), timeout.Token);
        await Assert.That(Encoding.ASCII.GetString(await command)).IsEqualTo("ok");
    }

    /// <summary>Detects a silent peer using a heartbeat without sending any SQL operations.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task TimesOutSilentPeer()
    {
        const int probeMilliseconds = 50;
        using var deadline = Deadline();
        await using var peer = await Peer.CreateAsync(deadline.Token);
        var opening = DatabaseLinkClient.OpenReactiveAsync(peer.ClientStream, TimeSpan.FromMilliseconds(probeMilliseconds), TimeSpan.FromSeconds(1), deadline.Token);
        _ = await DatabaseLinkFrame.ReadAsync(peer.ServerStream, DatabaseLinkFrame.MaximumRequestLength, deadline.Token);
        await DatabaseLinkFrame.WriteAsync(peer.ServerStream, Peer.Accepted, deadline.Token);
        await using var client = await opening;
        var probe = await DatabaseLinkWire.ReadAsync(peer.ServerStream, true, deadline.Token);
        await Assert.That(probe.Kind).IsEqualTo(DatabaseLinkKind.Ping);
        await Assert.That(async () => await client.Completion.WaitAsync(deadline.Token)).Throws<IOException>();
    }

    /// <summary>Creates one bounded transport test cancellation source.</summary>
    /// <returns>The owned deadline.</returns>
    private static CancellationTokenSource Deadline() => new(TimeSpan.FromSeconds(TimeoutSeconds));

    /// <summary>Supplies a deterministic release failure.</summary>
    /// <param name="cause">Failure to report on asynchronous disposal.</param>
    private sealed class FailingDisposalStream(IOException cause) : MemoryStream
    {
        /// <inheritdoc/>
        public override async ValueTask DisposeAsync()
        {
            await base.DisposeAsync();
            await ValueTask.FromException(cause);
        }
    }

    /// <summary>Owns both sides of a controlled loopback transport.</summary>
    private sealed class Peer : IAsyncDisposable
    {
        /// <summary>Accepted reactive protocol acknowledgement.</summary>
        internal static readonly byte[] Accepted = [0, 1];

        /// <summary>Owned client socket.</summary>
        private readonly TcpClient _client;

        /// <summary>Owned server socket.</summary>
        private readonly TcpClient _server;

        /// <summary>Initializes a new instance of the <see cref="Peer"/> class.</summary>
        /// <param name="client">Client socket.</param>
        /// <param name="server">Server socket.</param>
        private Peer(TcpClient client, TcpClient server)
        {
            _client = client;
            _server = server;
        }

        /// <summary>Gets the client transport.</summary>
        internal NetworkStream ClientStream => _client.GetStream();

        /// <summary>Gets the peer transport.</summary>
        internal NetworkStream ServerStream => _server.GetStream();

        /// <inheritdoc/>
        public ValueTask DisposeAsync()
        {
            _client.Dispose();
            _server.Dispose();
            return ValueTask.CompletedTask;
        }

        /// <summary>Connects a pair of local streams.</summary>
        /// <param name="cancellationToken">Connection deadline.</param>
        /// <returns>The owned pair.</returns>
        internal static async Task<Peer> CreateAsync(CancellationToken cancellationToken)
        {
            using var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            var client = new TcpClient();
            await client.ConnectAsync((IPEndPoint)listener.LocalEndpoint, cancellationToken);
            var server = await listener.AcceptTcpClientAsync(cancellationToken);
            return new(client, server);
        }

        /// <summary>Completes the standard reactive handshake.</summary>
        /// <param name="cancellationToken">Handshake deadline.</param>
        /// <returns>The opened client.</returns>
        internal async Task<DatabaseLinkClient> OpenAsync(CancellationToken cancellationToken)
        {
            var opening = DatabaseLinkClient.OpenReactiveAsync(ClientStream, cancellationToken);
            _ = await DatabaseLinkFrame.ReadAsync(ServerStream, DatabaseLinkFrame.MaximumRequestLength, cancellationToken);
            await DatabaseLinkFrame.WriteAsync(ServerStream, Accepted, cancellationToken);
            return await opening;
        }
    }
}
