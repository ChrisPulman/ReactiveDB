// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.IO.Pipelines;

namespace ReactiveDB.Tests;

/// <summary>In-memory transport whose peer decides when written bytes are accepted.</summary>
internal sealed class ControlledLinkStream : Stream
{
    /// <summary>Bytes sent by the peer.</summary>
    private readonly Pipe _incoming = new();

    /// <summary>Bytes accepted by the peer.</summary>
    private readonly Pipe _outgoing = new();

    /// <summary>Wakes readers after disposal.</summary>
    private readonly TaskCompletionSource<int> _disposal = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Completes when writes may continue.</summary>
    private TaskCompletionSource _accepting = Released();

    /// <summary>Completes when a write waits for the peer.</summary>
    private TaskCompletionSource _waiting = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <inheritdoc/>
    public override bool CanRead => true;

    /// <inheritdoc/>
    public override bool CanSeek => false;

    /// <inheritdoc/>
    public override bool CanWrite => true;

    /// <inheritdoc/>
    public override long Length => throw new NotSupportedException();

    /// <inheritdoc/>
    public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

    /// <summary>Gets or sets a value indicating whether a pending read notices disposal only through its token.</summary>
    internal bool IsDisposalSilent { get; set; }

    /// <summary>Gets the stream on which the peer writes.</summary>
    internal Stream PeerOutput => _incoming.Writer.AsStream();

    /// <summary>Gets the stream from which the peer reads.</summary>
    internal Stream PeerInput => _outgoing.Reader.AsStream();

    /// <summary>Gets a signal that a write waits for the peer.</summary>
    internal Task Waiting => _waiting.Task;

    /// <inheritdoc/>
    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        var reading = _incoming.Reader.AsStream(true).ReadAsync(buffer, cancellationToken).AsTask();
        return await await Task.WhenAny(reading, _disposal.Task);
    }

    /// <inheritdoc/>
    public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
    {
        var accepting = Volatile.Read(ref _accepting);
        if (!accepting.Task.IsCompleted)
        {
            _ = _waiting.TrySetResult();
        }

        await accepting.Task.WaitAsync(cancellationToken);
        _ = await _outgoing.Writer.WriteAsync(buffer, cancellationToken);
    }

    /// <inheritdoc/>
    public override void Flush()
    {
    }

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public override Task FlushAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    /// <inheritdoc/>
    public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    /// <inheritdoc/>
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    /// <inheritdoc/>
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    /// <inheritdoc/>
    public override void SetLength(long value) => throw new NotSupportedException();

    /// <summary>Stops accepting bytes.</summary>
    internal void Stall()
    {
        _waiting = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Volatile.Write(ref _accepting, new(TaskCreationOptions.RunContinuationsAsynchronously));
    }

    /// <summary>Accepts the waiting bytes and later ones.</summary>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void Accept() => _accepting.TrySetResult();

    /// <summary>Fails the waiting write.</summary>
    /// <param name="error">Transport failure.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void Fail(Exception error) => _accepting.TrySetException(error);

    /// <summary>Lets the peer read to the end of everything that was written.</summary>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void EndOutput() => _outgoing.Writer.Complete();

    /// <summary>Opens a reactive client on this transport.</summary>
    /// <param name="cancellationToken">Test deadline.</param>
    /// <returns>The negotiated client.</returns>
    internal async Task<DatabaseLinkClient> OpenAsync(CancellationToken cancellationToken)
    {
        var opening = DatabaseLinkClient.OpenReactiveAsync(this, cancellationToken);
        _ = await DatabaseLinkFrame.ReadAsync(PeerInput, DatabaseLinkFrame.MaximumRequestLength, cancellationToken);
        byte[] accepted = [0, 1];
        await DatabaseLinkFrame.WriteAsync(PeerOutput, accepted, cancellationToken);
        return await opening;
    }

    /// <summary>Serves a session that only answers heartbeats.</summary>
    /// <param name="timeout">Longest silence of the peer.</param>
    /// <param name="cancellationToken">Test deadline.</param>
    /// <returns>Session completion.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal Task ServeAsync(TimeSpan timeout, CancellationToken cancellationToken) => DatabaseLinkSession.ServeAsync(
        this,
        static (_, _, _) => ValueTask.FromResult(false),
        static (_, _) => throw new NotSupportedException(),
        static (_, _) => throw new NotSupportedException(),
        timeout,
        cancellationToken);

    /// <inheritdoc/>
    protected override void Dispose(bool disposing)
    {
        if (disposing && !IsDisposalSilent)
        {
            _ = _disposal.TrySetException(new ObjectDisposedException(nameof(ControlledLinkStream)));
            _ = _disposal.Task.Exception;
        }

        base.Dispose(disposing);
    }

    /// <summary>Creates a signal that lets writes pass.</summary>
    /// <returns>Completed signal.</returns>
    private static TaskCompletionSource Released()
    {
        var released = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        released.SetResult();
        return released;
    }
}
