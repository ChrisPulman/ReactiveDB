// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Represents a validated HTTP object that supports bounded asynchronous reads.</summary>
public sealed partial class HttpObject
{
    /// <summary>Opens an independent seekable asynchronous reader for this object.</summary>
    /// <returns>A caller-owned read-only stream.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Stream OpenRead() => new ObjectStream(this);

    /// <summary>Adapts an HTTP object to an independent asynchronous seekable stream.</summary>
    /// <param name="source">Shared immutable object metadata and reader.</param>
    private sealed class ObjectStream(HttpObject source) : Stream
    {
        /// <summary>Current independent cursor position.</summary>
        private long _position;

        /// <summary>Whether this stream has been disposed.</summary>
        private bool _disposed;

        /// <inheritdoc/>
        public override bool CanRead => !_disposed;

        /// <inheritdoc/>
        public override bool CanSeek => !_disposed;

        /// <inheritdoc/>
        public override bool CanWrite => false;

        /// <inheritdoc/>
        public override long Length
        {
            get
            {
                ObjectDisposedException.ThrowIf(_disposed, this);
                return source.Length;
            }
        }

        /// <inheritdoc/>
        public override long Position
        {
            get
            {
                ObjectDisposedException.ThrowIf(_disposed, this);
                return _position;
            }

            set
            {
                ObjectDisposedException.ThrowIf(_disposed, this);
                ArgumentOutOfRangeException.ThrowIfNegative(value);
                _position = value;
            }
        }

        /// <inheritdoc/>
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException("Synchronous reads are not supported.");

        /// <inheritdoc/>
        public override int Read(Span<byte> buffer) => throw new NotSupportedException("Synchronous reads are not supported.");

        /// <inheritdoc/>
        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(buffer);
            return ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();
        }

        /// <inheritdoc/>
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            cancellationToken.ThrowIfCancellationRequested();
            if (buffer.IsEmpty || _position >= source.Length)
            {
                return 0;
            }

            var count = await source.ReadAsync(_position, buffer, cancellationToken).ConfigureAwait(false);
            _position += count;
            return count;
        }

        /// <inheritdoc/>
        public override long Seek(long offset, SeekOrigin origin)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            var basis = origin switch
            {
                SeekOrigin.Begin => 0,
                SeekOrigin.Current => _position,
                SeekOrigin.End => source.Length,
                _ => throw new ArgumentException("Invalid seek origin.", nameof(origin)),
            };
            long position;
            try
            {
                position = checked(basis + offset);
            }
            catch (OverflowException)
            {
                throw new IOException("The seek position is outside the supported range.");
            }

            if (position < 0)
            {
                throw new IOException("The seek position cannot be negative.");
            }

            _position = position;
            return position;
        }

        /// <inheritdoc/>
        public override void Flush() => ObjectDisposedException.ThrowIf(_disposed, this);

        /// <inheritdoc/>
        public override Task FlushAsync(CancellationToken cancellationToken)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            cancellationToken.ThrowIfCancellationRequested();
            return Task.CompletedTask;
        }

        /// <inheritdoc/>
        public override void SetLength(long value) => throw new NotSupportedException("The stream is read-only.");

        /// <inheritdoc/>
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException("The stream is read-only.");

        /// <inheritdoc/>
        protected override void Dispose(bool disposing)
        {
            _disposed = true;
            base.Dispose(disposing);
        }
    }
}
