// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;
using System.Net;

namespace ReactiveDB;

/// <summary>Streams caller-owned content for publication.</summary>
public sealed partial class HttpObject
{
    /// <summary>Transmits exactly one caller-provided stream without permitting replay.</summary>
    /// <param name="source">Readable source, left open.</param>
    /// <param name="sourceLength">Declared number of source bytes.</param>
    /// <param name="deadline">Linked caller cancellation and data request deadline, including tokenless serialization.</param>
    private sealed class UploadContent(Stream source, long sourceLength, CancellationToken deadline) : HttpContent
    {
        /// <summary>Maximum requested transfer buffer size.</summary>
        private const int BufferSize = 64 * 1024;

        /// <summary>Whether serialization has already started.</summary>
        private int _started;

        /// <summary>Gets a value indicating whether the full source and EOF were verified.</summary>
        internal bool Completed { get; private set; }

        /// <inheritdoc/>
        protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context) =>
            CopyAsync(stream, deadline);

        /// <inheritdoc/>
        protected override bool TryComputeLength(out long length)
        {
            length = sourceLength;
            return true;
        }

        /// <summary>Copies exactly the declared length and verifies the source ends there.</summary>
        /// <param name="destination">HTTP request body stream.</param>
        /// <param name="token">Caller cancellation.</param>
        /// <returns>Completion of serialization.</returns>
        /// <exception cref="InvalidOperationException">Serialization was already attempted.</exception>
        /// <exception cref="InvalidDataException">The source does not match its declared length.</exception>
        private async Task CopyAsync(Stream destination, CancellationToken token)
        {
            if (Interlocked.Exchange(ref _started, 1) != 0)
            {
                throw new InvalidOperationException("Upload content cannot be replayed.");
            }

            token.ThrowIfCancellationRequested();
            var buffer = ArrayPool<byte>.Shared.Rent(BufferSize);
            try
            {
                var remaining = sourceLength;
                while (remaining > 0)
                {
                    token.ThrowIfCancellationRequested();
                    var requested = (int)Math.Min(remaining, BufferSize);
                    var read = await source.ReadAsync(buffer.AsMemory(0, requested), token).ConfigureAwait(false);
                    if (read == 0)
                    {
                        throw new InvalidDataException("Upload source is shorter than its declared length.");
                    }

                    await destination.WriteAsync(buffer.AsMemory(0, read), token).ConfigureAwait(false);
                    remaining -= read;
                }

                token.ThrowIfCancellationRequested();
                if (await source.ReadAsync(buffer.AsMemory(0, 1), token).ConfigureAwait(false) != 0)
                {
                    throw new InvalidDataException("Upload source is longer than its declared length.");
                }

                token.ThrowIfCancellationRequested();
                Completed = true;
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(buffer, clearArray: true);
            }
        }
    }
}
