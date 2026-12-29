// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;

namespace ReactiveDB.Tests;

/// <summary>Checks that canceled callers and lost transports leave clear results on a shared reactive client.</summary>
public sealed class DatabaseLinkLossTests
{
    /// <summary>Bounded test lifetime in seconds.</summary>
    private const int TimeoutSeconds = TestHangGuard.Seconds;

    /// <summary>Message of a broken transport.</summary>
    private const string Unplugged = "Unplugged.";

    /// <summary>Canceling one watch while its request is being written must not close the connection of the others.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task CancellationDuringWriteKeepsConnection()
    {
        using var deadline = Deadline();
        using var caller = new CancellationTokenSource();
        await using var stream = new ControlledLinkStream();
        await using var client = await stream.OpenAsync(deadline.Token);
        stream.Stall();
        await using var watch = client.WatchQueryAsync("rows", caller.Token).GetAsyncEnumerator(caller.Token);
        var pending = watch.MoveNextAsync().AsTask();
        await stream.Waiting.WaitAsync(deadline.Token);
        var queued = client.ExecuteAsync("queued", caller.Token);
        await caller.CancelAsync();
        await Assert.That(async () => await pending).Throws<OperationCanceledException>();
        await Assert.That(async () => await queued).Throws<OperationCanceledException>();
        stream.Accept();
        var subscribed = await DatabaseLinkWire.ReadAsync(stream.PeerInput, true, deadline.Token);
        await Assert.That(subscribed.Kind).IsEqualTo(DatabaseLinkKind.Subscribe);
        var removed = await DatabaseLinkWire.ReadAsync(stream.PeerInput, true, deadline.Token);
        await Assert.That(removed.Kind).IsEqualTo(DatabaseLinkKind.Unsubscribe);
        await Assert.That(removed.Id).IsEqualTo(subscribed.Id);
        var command = client.ExecuteAsync("valid", deadline.Token);
        var request = await DatabaseLinkWire.ReadAsync(stream.PeerInput, true, deadline.Token);
        await Assert.That(Encoding.ASCII.GetString(request.Payload)).IsEqualTo("valid");
        await DatabaseLinkWire.WriteAsync(stream.PeerOutput, DatabaseLinkKind.Result, request.Id, 0, "ok"u8.ToArray(), deadline.Token);
        await Assert.That(Encoding.ASCII.GetString(await command)).IsEqualTo("ok");
    }

    /// <summary>A failed write ends the connection as a transport failure, and later calls say so.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task WriteFailureReportsLostConnection()
    {
        using var deadline = Deadline();
        await using var stream = new ControlledLinkStream();
        await using var client = await stream.OpenAsync(deadline.Token);
        stream.Stall();
        var command = client.ExecuteAsync("write", deadline.Token);
        await stream.Waiting.WaitAsync(deadline.Token);
        var waiting = client.ExecuteAsync("next", deadline.Token);
        stream.Fail(new IOException(Unplugged));
        await Assert.That(async () => await command).Throws<IOException>();
        await Assert.That(async () => await waiting).Throws<IOException>();
        await Assert.That(async () => await client.Completion.WaitAsync(deadline.Token)).Throws<IOException>();
        await Assert.That(async () => await client.ExecuteAsync("late", deadline.Token)).Throws<IOException>();
        await using var watch = client.WatchQueryAsync("late", deadline.Token).GetAsyncEnumerator(deadline.Token);
        await Assert.That(async () => await watch.MoveNextAsync()).Throws<IOException>();
        await client.DisposeAsync();
        await Assert.That(async () => await client.ExecuteAsync("disposed", deadline.Token)).Throws<ObjectDisposedException>();
    }

    /// <summary>A failed write reports its original cause to the caller and the connection supervisor.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task WriteFailureReportsItsCause()
    {
        using var deadline = Deadline();
        await using var stream = new ControlledLinkStream { IsDisposalSilent = true };
        await using var client = await stream.OpenAsync(deadline.Token);
        stream.Stall();
        var command = client.ExecuteAsync("write", deadline.Token);
        await stream.Waiting.WaitAsync(deadline.Token);
        var cause = new IOException(Unplugged);
        stream.Fail(cause);
        var failure = await Assert.That(async () => await command).Throws<IOException>();
        await Assert.That(ReferenceEquals(failure!.InnerException, cause)).IsTrue();
        var terminal = await Assert.That(async () => await client.Completion.WaitAsync(deadline.Token)).Throws<IOException>();
        await Assert.That(ReferenceEquals(terminal, cause)).IsTrue();
    }

    /// <summary>A subscription whose request could not be written reports the lost connection and its cause.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task FailedSubscriptionReportsItsCause()
    {
        using var deadline = Deadline();
        await using var stream = new ControlledLinkStream { IsDisposalSilent = true };
        await using var client = await stream.OpenAsync(deadline.Token);
        stream.Stall();
        await using var watch = client.WatchQueryAsync("rows", deadline.Token).GetAsyncEnumerator(deadline.Token);
        var pending = watch.MoveNextAsync().AsTask();
        await stream.Waiting.WaitAsync(deadline.Token);
        var cause = new IOException(Unplugged);
        stream.Fail(cause);
        var failure = await Assert.That(async () => await pending).Throws<IOException>();
        await Assert.That(ReferenceEquals(failure!.InnerException, cause)).IsTrue();
        await Assert.That(failure.Message).DoesNotContain("may have completed");
    }

    /// <summary>A result that is not a list of rows is a protocol error, also for the calls after it.</summary>
    /// <param name="payload">Invalid JSON structure.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("{}")]
    [Arguments("[1]")]
    public async Task RejectsPayloadWithoutRows(string payload)
    {
        using var deadline = Deadline();
        await using var stream = new ControlledLinkStream();
        await using var client = await stream.OpenAsync(deadline.Token);
        await using var watch = client.WatchQueryAsync("rows", deadline.Token).GetAsyncEnumerator(deadline.Token);
        var pending = watch.MoveNextAsync().AsTask();
        var request = await DatabaseLinkWire.ReadAsync(stream.PeerInput, true, deadline.Token);
        await DatabaseLinkWire.WriteAsync(stream.PeerOutput, DatabaseLinkKind.Snapshot, request.Id, 1, Encoding.UTF8.GetBytes(payload), deadline.Token);
        await Assert.That(async () => await pending).Throws<InvalidDataException>();
        await Assert.That(async () => await client.ExecuteAsync("late", deadline.Token)).Throws<InvalidDataException>();
    }

    /// <summary>Disposal wakes a stalled writer, a queued caller and an open watch without waiting for the peer.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task DisposalReleasesStalledWriters()
    {
        using var deadline = Deadline();
        await using var stream = new ControlledLinkStream();
        var client = await stream.OpenAsync(deadline.Token);
        await using var watch = client.WatchQueryAsync("rows", deadline.Token).GetAsyncEnumerator(deadline.Token);
        var observed = watch.MoveNextAsync().AsTask();
        _ = await DatabaseLinkWire.ReadAsync(stream.PeerInput, true, deadline.Token);
        stream.Stall();
        var written = client.ExecuteAsync("written", deadline.Token);
        await stream.Waiting.WaitAsync(deadline.Token);
        var queued = client.ExecuteAsync("queued", deadline.Token);
        await client.DisposeAsync().AsTask().WaitAsync(deadline.Token);
        await Assert.That(async () => await written).Throws<ObjectDisposedException>();
        await Assert.That(async () => await queued).Throws<ObjectDisposedException>();
        await Assert.That(await observed).IsFalse();
        await Assert.That(client.Completion.IsCompletedSuccessfully).IsTrue();
    }

    /// <summary>The enumerator can end a watch separately from the token of the method, and the connection survives.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task EndsWatchByMethodOrEnumeratorToken()
    {
        using var deadline = Deadline();
        using var enumeration = new CancellationTokenSource();
        await using var stream = new ControlledLinkStream();
        await using var client = await stream.OpenAsync(deadline.Token);
        await using (var ended = client.WatchQueryAsync("rows", deadline.Token).GetAsyncEnumerator(enumeration.Token))
        {
            var last = ended.MoveNextAsync().AsTask();
            var first = await DatabaseLinkWire.ReadAsync(stream.PeerInput, true, deadline.Token);
            await DatabaseLinkWire.WriteAsync(stream.PeerOutput, DatabaseLinkKind.Completed, first.Id, 0, ReadOnlyMemory<byte>.Empty, deadline.Token);
            await Assert.That(await last).IsFalse();
        }

        var released = await DatabaseLinkWire.ReadAsync(stream.PeerInput, true, deadline.Token);
        await Assert.That(released.Kind).IsEqualTo(DatabaseLinkKind.Unsubscribe);
        await using var watch = client.WatchQueryAsync("rows", deadline.Token).GetAsyncEnumerator(enumeration.Token);
        var pending = watch.MoveNextAsync().AsTask();
        _ = await DatabaseLinkWire.ReadAsync(stream.PeerInput, true, deadline.Token);
        await enumeration.CancelAsync();
        await Assert.That(async () => await pending).Throws<OperationCanceledException>();
        await Assert.That(client.Completion.IsCompleted).IsFalse();
    }

    /// <summary>Request identifiers end with a clear error instead of being reused.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task RejectsExhaustedIdentifiers()
    {
        await Assert.That(DatabaseLinkClient.PositiveId(int.MaxValue)).IsEqualTo(int.MaxValue);
        await Assert.That(static () => DatabaseLinkClient.PositiveId(int.MinValue)).Throws<InvalidOperationException>();
    }

    /// <summary>Creates a bounded test lifetime.</summary>
    /// <returns>Cancellation deadline.</returns>
    private static CancellationTokenSource Deadline() => new(TimeSpan.FromSeconds(TimeoutSeconds));
}
