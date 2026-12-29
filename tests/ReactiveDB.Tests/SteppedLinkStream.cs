// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.IO.Pipelines;

namespace ReactiveDB.Tests;

/// <summary>In-memory transport that hands requests to the reader on the thread of the test, and can hold an answer before or behind its bytes.</summary>
internal sealed class SteppedLinkStream : Stream
{
    /// <summary>Bytes that the session has written.</summary>
    private readonly Pipe _answers = new();

    /// <summary>Protects the state of the reader.</summary>
    private readonly Lock _gate = new();

    /// <summary>Completes when a write is held.</summary>
    private readonly TaskCompletionSource _holding = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Completes when the held write may continue.</summary>
    private readonly TaskCompletionSource _release = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Requests of the peer. A waiting read continues on the thread that delivers.</summary>
    private readonly Pipe _requests = new(new(readerScheduler: PipeScheduler.Inline, useSynchronizationContext: false));

    /// <summary>Delivered bytes that the session has not read.</summary>
    private int _unread;

    /// <summary>Whether the last read started after all delivered bytes.</summary>
    private bool _isReading;

    /// <summary>Whether writes are held before their bytes.</summary>
    private volatile bool _isHeldBefore;

    /// <summary>Whether writes are held behind their bytes.</summary>
    private volatile bool _isHeldBehind;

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

    /// <summary>Gets the stream from which the peer reads.</summary>
    internal Stream Answers => _answers.Reader.AsStream();

    /// <summary>Gets a signal that a write is held.</summary>
    internal Task Holding => _holding.Task;

    /// <summary>Gets a value indicating whether the session has dealt with every request and waits for the next one.</summary>
    internal bool IsReading
    {
        get
        {
            lock (_gate)
            {
                return _isReading;
            }
        }
    }

    /// <inheritdoc/>
    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            _isReading = _unread == 0;
        }

        var length = await _requests.Reader.AsStream(true).ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
        lock (_gate)
        {
            _unread -= length;
        }

        return length;
    }

    /// <inheritdoc/>
    public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
    {
        await HoldAsync(_isHeldBefore, cancellationToken);
        _ = await _answers.Writer.WriteAsync(buffer, cancellationToken);
    }

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public override Task FlushAsync(CancellationToken cancellationToken) => HoldAsync(_isHeldBehind, cancellationToken);

    /// <inheritdoc/>
    public override void Flush()
    {
    }

    /// <inheritdoc/>
    public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    /// <inheritdoc/>
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    /// <inheritdoc/>
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    /// <inheritdoc/>
    public override void SetLength(long value) => throw new NotSupportedException();

    /// <summary>Holds writes until the release.</summary>
    /// <param name="isDelivered">Whether the peer receives the bytes of a held write.</param>
    internal void Hold(bool isDelivered)
    {
        _isHeldBefore = !isDelivered;
        _isHeldBehind = isDelivered;
    }

    /// <summary>Lets all writes continue.</summary>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void Release() => _release.SetResult();

    /// <summary>Delivers a request. The session has dealt with it as far as possible when the task completes.</summary>
    /// <param name="kind">Request kind.</param>
    /// <param name="id">Correlation identifier.</param>
    /// <param name="name">Operation name, or nothing for a control frame.</param>
    /// <returns>Delivery completion.</returns>
    internal async Task DeliverAsync(DatabaseLinkKind kind, int id, string name)
    {
        await using var frame = new MemoryStream();
        await DatabaseLinkWire.WriteAsync(frame, kind, id, 0, System.Text.Encoding.ASCII.GetBytes(name), CancellationToken.None);

        // A pool thread has no context of the test, so the reader continues on it at once.
        var request = frame.ToArray();
        lock (_gate)
        {
            _unread += request.Length;
            _isReading = false;
        }

        _ = await Task.Run(() => _requests.Writer.WriteAsync(request).AsTask());
    }

    /// <summary>Waits for the release when this point of the write is held.</summary>
    /// <param name="isHeld">Whether the point is held.</param>
    /// <param name="cancellationToken">Write cancellation.</param>
    /// <returns>Completion when the write may continue.</returns>
    private async Task HoldAsync(bool isHeld, CancellationToken cancellationToken)
    {
        if (!isHeld)
        {
            return;
        }

        _ = _holding.TrySetResult();
        await _release.Task.WaitAsync(cancellationToken);
    }
}
