// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;

namespace ReactiveDB.Tests;

/// <summary>Checks what a client reports about a command without an answer, and which answers it accepts.</summary>
public sealed class DatabaseLinkCommandTests
{
    /// <summary>Deadline for transport tests.</summary>
    private const int TimeoutSeconds = TestHangGuard.Seconds;

    /// <summary>Commands that one connection keeps without an answer.</summary>
    private const int MaximumCommands = 32;

    /// <summary>Part of every error about a command that the server may have executed.</summary>
    private const string Uncertainty = "may have completed";

    /// <summary>Negative frame length.</summary>
    private static readonly byte[] InvalidLength = [byte.MaxValue, byte.MaxValue, byte.MaxValue, byte.MaxValue];

    /// <summary>An answer that belongs to subscriptions ends the connection for good, and the command may have been executed.</summary>
    /// <param name="kindCode">Answer that is valid on the wire, but not for a command.</param>
    /// <param name="rows">Rows that this kind of answer needs.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments((byte)DatabaseLinkKind.Completed, "")]
    [Arguments((byte)DatabaseLinkKind.Snapshot, "[]")]
    [Arguments((byte)DatabaseLinkKind.Update, "[]")]
    public async Task InvalidAnswerIsFinalAndUncertain(byte kindCode, string rows)
    {
        using var deadline = Deadline();
        await using var stream = new ControlledLinkStream();
        var client = await stream.OpenAsync(deadline.Token);
        var attempts = 0;
        await using var link = new ReconnectingDatabaseLink(token =>
        {
            _ = Interlocked.Increment(ref attempts);
            return Task.FromResult(client);
        });
        var command = link.ExecuteAsync("write", deadline.Token);
        var request = await ReadRequestAsync(stream, deadline.Token);
        await DatabaseLinkWire.WriteAsync(stream.PeerOutput, (DatabaseLinkKind)kindCode, request.Id, 0, Encoding.ASCII.GetBytes(rows), deadline.Token);
        var failure = await Assert.That(async () => await command).Throws<InvalidDataException>();
        await Assert.That(failure!.Message).Contains(Uncertainty);
        await Assert.That(async () => await client.Completion.WaitAsync(deadline.Token)).Throws<InvalidDataException>();
        await foreach (var state in link.WatchStateAsync(deadline.Token))
        {
            if (state == DatabaseLinkConnectionState.Faulted)
            {
                break;
            }
        }

        _ = await Assert.That(async () => await link.ExecuteAsync("late", deadline.Token)).Throws<InvalidDataException>();
        await Assert.That(attempts).IsEqualTo(1);
        await Assert.That(await RemainingAsync(stream)).IsEqualTo(0);
    }

    /// <summary>A subscription accepts one snapshot and then only updates.</summary>
    /// <param name="kinds">First letters of the received frames. Only the last one is invalid.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("U")]
    [Arguments("SS")]
    [Arguments("SUS")]
    [Arguments("R")]
    [Arguments("SR")]
    public async Task RequiresSnapshotBeforeUpdates(string kinds)
    {
        using var deadline = Deadline();
        await using var stream = new ControlledLinkStream();
        await using var client = await stream.OpenAsync(deadline.Token);
        await using var watch = client.WatchQueryAsync("rows", deadline.Token).GetAsyncEnumerator(deadline.Token);
        for (var index = 0; index < kinds.Length; index++)
        {
            var pending = watch.MoveNextAsync().AsTask();
            if (index == 0)
            {
                _ = await ReadRequestAsync(stream, deadline.Token);
            }

            var kind = kinds[index] switch
            {
                'S' => DatabaseLinkKind.Snapshot,
                'U' => DatabaseLinkKind.Update,
                _ => DatabaseLinkKind.Result,
            };
            await DatabaseLinkWire.WriteAsync(stream.PeerOutput, kind, 1, index, "[]"u8.ToArray(), deadline.Token);
            if (index < kinds.Length - 1)
            {
                await Assert.That(await pending).IsTrue();
            }
            else
            {
                await Assert.That(async () => await pending).Throws<InvalidDataException>();
            }
        }

        await Assert.That(async () => await client.Completion.WaitAsync(deadline.Token)).Throws<InvalidDataException>();
    }

    /// <summary>Only a command that was sent before its caller gave up may have been executed. Neither is sent again.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task CancellationTellsWhetherCommandWasSent()
    {
        using var deadline = Deadline();
        using var caller = new CancellationTokenSource();
        await using var stream = new ControlledLinkStream();
        await using var client = await stream.OpenAsync(deadline.Token);
        var answered = client.ExecuteAsync("answered", caller.Token);
        _ = await ReadRequestAsync(stream, deadline.Token);
        stream.Stall();
        var written = client.ExecuteAsync("written", caller.Token);
        await stream.Waiting.WaitAsync(deadline.Token);
        var queued = client.ExecuteAsync("queued", caller.Token);
        await caller.CancelAsync();
        foreach (var sent in new[] { answered, written })
        {
            var uncertain = await Assert.That(async () => await sent).Throws<OperationCanceledException>();
            await Assert.That(uncertain!.Message).Contains(Uncertainty);
            await Assert.That(uncertain.CancellationToken).IsEqualTo(caller.Token);
        }

        var unsent = await Assert.That(async () => await queued).Throws<OperationCanceledException>();
        await Assert.That(unsent!.Message).DoesNotContain(Uncertainty);
        var early = await Assert.That(async () => await client.ExecuteAsync("early", caller.Token)).Throws<OperationCanceledException>();
        await Assert.That(early!.Message).DoesNotContain(Uncertainty);
        stream.Accept();
        await Assert.That(Encoding.ASCII.GetString((await ReadRequestAsync(stream, deadline.Token)).Payload)).IsEqualTo("written");
        var next = client.ExecuteAsync("next", deadline.Token);
        var request = await ReadRequestAsync(stream, deadline.Token);
        await Assert.That(Encoding.ASCII.GetString(request.Payload)).IsEqualTo("next");
        await DatabaseLinkWire.WriteAsync(stream.PeerOutput, DatabaseLinkKind.Result, request.Id, 0, "ok"u8.ToArray(), deadline.Token);
        _ = await next;
    }

    /// <summary>A client never has more commands without an answer than a server accepts, also when callers stop waiting.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task KeepsCommandsWithinServerLimit()
    {
        using var deadline = Deadline();
        using var caller = new CancellationTokenSource();
        await using var stream = new ControlledLinkStream();
        await using var client = await stream.OpenAsync(deadline.Token);
        var canceled = client.ExecuteAsync("first", caller.Token);
        var requests = new List<DatabaseLinkMessage> { await ReadRequestAsync(stream, deadline.Token) };
        var commands = new List<Task>();
        for (var index = 1; index < MaximumCommands; index++)
        {
            commands.Add(client.ExecuteAsync("command", deadline.Token));
            requests.Add(await ReadRequestAsync(stream, deadline.Token));
        }

        await caller.CancelAsync();
        await Assert.That(async () => await canceled).Throws<OperationCanceledException>();
        var waiting = client.ExecuteAsync("waiting", deadline.Token);
        await using var watch = client.WatchQueryAsync("rows", deadline.Token).GetAsyncEnumerator(deadline.Token);
        var pending = watch.MoveNextAsync().AsTask();

        // The server still works on the canceled command, so the next one must not overtake the subscription.
        var subscribed = await ReadRequestAsync(stream, deadline.Token);
        await Assert.That(subscribed.Kind).IsEqualTo(DatabaseLinkKind.Subscribe);
        await DatabaseLinkWire.WriteAsync(stream.PeerOutput, DatabaseLinkKind.Completed, subscribed.Id, 0, ReadOnlyMemory<byte>.Empty, deadline.Token);
        await Assert.That(await pending).IsFalse();
        await Assert.That((await ReadRequestAsync(stream, deadline.Token)).Kind).IsEqualTo(DatabaseLinkKind.Unsubscribe);
        await DatabaseLinkWire.WriteAsync(stream.PeerOutput, DatabaseLinkKind.Result, requests[0].Id, 0, "ok"u8.ToArray(), deadline.Token);
        requests[0] = await ReadRequestAsync(stream, deadline.Token);
        await Assert.That(Encoding.ASCII.GetString(requests[0].Payload)).IsEqualTo("waiting");
        foreach (var request in requests)
        {
            await DatabaseLinkWire.WriteAsync(stream.PeerOutput, DatabaseLinkKind.Result, request.Id, 0, "ok"u8.ToArray(), deadline.Token);
        }

        await Task.WhenAll([.. commands, waiting]).WaitAsync(deadline.Token);
    }

    /// <summary>The sequential client also separates a command that was sent from one that still waited.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task SequentialCancellationTellsWhetherCommandWasSent()
    {
        using var deadline = Deadline();
        using var caller = new CancellationTokenSource();
        await using var stream = new ControlledLinkStream();
        await using var client = DatabaseLinkClient.OpenSequential(stream);
        var sent = client.ExecuteAsync("sent", caller.Token);
        _ = await DatabaseLinkFrame.ReadAsync(stream.PeerInput, DatabaseLinkFrame.MaximumRequestLength, deadline.Token);
        var queued = client.ExecuteAsync("queued", caller.Token);
        await caller.CancelAsync();
        var uncertain = await Assert.That(async () => await sent).Throws<OperationCanceledException>();
        await Assert.That(uncertain!.Message).Contains(Uncertainty);
        var unsent = await Assert.That(async () => await queued).Throws<OperationCanceledException>();
        await Assert.That(unsent!.Message).DoesNotContain(Uncertainty);
    }

    /// <summary>A command that is cancelled at the moment the writer becomes free is not sent, and the connection stays usable.</summary>
    /// <param name="isReactive">Whether the client is reactive.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task CancellationWithFreeWriterSendsNothing(bool isReactive)
    {
        using var deadline = Deadline();
        using var caller = new CancellationTokenSource();
        using var isFree = new ManualResetEventSlim();
        var isCancelling = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var stream = new ControlledLinkStream();
        await using var client = isReactive ? await stream.OpenAsync(deadline.Token) : DatabaseLinkClient.OpenSequential(stream);
        stream.Stall();
        var holder = client.ExecuteAsync("holder", deadline.Token);
        await stream.Waiting.WaitAsync(deadline.Token);
        var delayed = client.ExecuteAsync("delayed", caller.Token);

        // The newest registration runs first, so the wait of the command learns of the cancellation only after the writer became free.
        await using var registration = caller.Token.UnsafeRegister(
            static state =>
            {
                var (started, free, token) = ((TaskCompletionSource, ManualResetEventSlim, CancellationToken))state!;
                started.SetResult();
                free.Wait(token);
            },
            (isCancelling, isFree, deadline.Token));
        var cancelling = caller.CancelAsync();
        await isCancelling.Task.WaitAsync(deadline.Token);
        stream.Accept();
        await AnswerAsync("holder");
        _ = await holder;
        isFree.Set();
        await cancelling;
        var unsent = await Assert.That(async () => await delayed).Throws<OperationCanceledException>();
        await Assert.That(unsent!.Message).DoesNotContain(Uncertainty);
        var next = client.ExecuteAsync("next", deadline.Token);
        await AnswerAsync("next");
        await Assert.That(await next).IsEquivalentTo("ok"u8.ToArray());

        async Task AnswerAsync(string expected)
        {
            if (isReactive)
            {
                var request = await ReadRequestAsync(stream, deadline.Token);
                await Assert.That(Encoding.ASCII.GetString(request.Payload)).IsEqualTo(expected);
                await DatabaseLinkWire.WriteAsync(stream.PeerOutput, DatabaseLinkKind.Result, request.Id, 0, "ok"u8.ToArray(), deadline.Token);
                return;
            }

            var frame = await DatabaseLinkFrame.ReadAsync(stream.PeerInput, DatabaseLinkFrame.MaximumRequestLength, deadline.Token);
            await Assert.That(Encoding.ASCII.GetString(frame.AsSpan(1))).IsEqualTo(expected);
            await DatabaseLinkFrame.WriteAsync(stream.PeerOutput, "\0ok"u8.ToArray(), deadline.Token);
        }
    }

    /// <summary>The sequential client reports an unknown outcome after a lost connection and after an invalid answer.</summary>
    /// <param name="isInvalid">Whether the server sends an invalid length instead of closing.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task SequentialFailureIsUncertain(bool isInvalid)
    {
        using var deadline = Deadline();
        await using var stream = new ControlledLinkStream();
        await using var client = DatabaseLinkClient.OpenSequential(stream);
        var command = client.ExecuteAsync("write", deadline.Token);
        _ = await DatabaseLinkFrame.ReadAsync(stream.PeerInput, DatabaseLinkFrame.MaximumRequestLength, deadline.Token);
        if (isInvalid)
        {
            await stream.PeerOutput.WriteAsync(InvalidLength, deadline.Token);
        }
        else
        {
            await stream.PeerOutput.DisposeAsync();
        }

        Exception? failure = isInvalid
            ? await Assert.That(async () => await command).Throws<InvalidDataException>()
            : await Assert.That(async () => await command).Throws<EndOfStreamException>();
        await Assert.That(failure!.Message).Contains(Uncertainty);
    }

    /// <summary>Creates a bounded test lifetime.</summary>
    /// <returns>Cancellation deadline.</returns>
    private static CancellationTokenSource Deadline() => new(TimeSpan.FromSeconds(TimeoutSeconds));

    /// <summary>Reads the next request of the client.</summary>
    /// <param name="stream">Controlled transport.</param>
    /// <param name="token">Test deadline.</param>
    /// <returns>The request.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static Task<DatabaseLinkMessage> ReadRequestAsync(ControlledLinkStream stream, CancellationToken token) => DatabaseLinkWire.ReadAsync(stream.PeerInput, true, token);

    /// <summary>Counts bytes that the client sent and nobody has read.</summary>
    /// <param name="stream">Controlled transport.</param>
    /// <returns>Number of bytes.</returns>
    private static async Task<int> RemainingAsync(ControlledLinkStream stream)
    {
        stream.EndOutput();
        return await stream.PeerInput.ReadAsync(new byte[1]);
    }
}
