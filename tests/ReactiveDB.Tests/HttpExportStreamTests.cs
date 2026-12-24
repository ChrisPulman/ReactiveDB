// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Net;

namespace ReactiveDB.Tests;

/// <summary>Checks publication consumes large fragmented async-only streams without closing them.</summary>
public sealed class HttpExportStreamTests
{
    /// <summary>Payload spanning multiple pooled copy buffers.</summary>
    private const int PayloadLength = 170_000;

    /// <summary>Accepted successful PUT statuses.</summary>
    /// <param name="status">Data and manifest response status.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(HttpStatusCode.OK)]
    [Arguments(HttpStatusCode.NoContent)]
    public async Task FragmentedSourcePublishesExactBytesAndStaysOpenAsync(HttpStatusCode status)
    {
        var expected = new byte[PayloadLength];
        for (var index = 0; index < expected.Length; index++)
        {
            expected[index] = (byte)(index % byte.MaxValue);
        }

        byte[]? uploaded = null;
        var requests = 0;
        using var handler = new HttpExportHandler((request, bytes) =>
        {
            requests++;
            if (request.RequestUri == HttpExportHandler.Data)
            {
                uploaded = bytes;
            }

            var response = new HttpResponseMessage(status);
            response.Headers.ETag = new("\"v1\"");
            return response;
        });
        using var client = HttpFixture.Client(handler);
        await using var source = new FragmentedSource(expected);
        await HttpObject.PublishAsync(
            client,
            HttpExportHandler.Data,
            HttpExportHandler.Manifest,
            source,
            PayloadLength,
            CancellationToken.None);
        await Assert.That(uploaded).IsNotNull();
        await Assert.That(uploaded!.AsSpan().SequenceEqual(expected)).IsTrue();
        const int publicationRequests = 2;
        await Assert.That(requests).IsEqualTo(publicationRequests);
        await Assert.That(source.ReadCalls).IsGreaterThan(publicationRequests);
        await Assert.That(source.Consumed).IsEqualTo(PayloadLength);
        await Assert.That(source.CanRead).IsTrue();
    }

    /// <summary>Exposes short asynchronous reads without synchronous or seek support.</summary>
    /// <param name="bytes">Stable source content.</param>
    private sealed class FragmentedSource(byte[] bytes) : Stream
    {
        /// <summary>Maximum bytes returned by one read.</summary>
        private const int FragmentSize = 137;

        /// <summary>Whether this caller-owned stream has been disposed.</summary>
        private bool _disposed;

        /// <inheritdoc />
        public override bool CanRead => !_disposed;

        /// <inheritdoc />
        public override bool CanSeek => false;

        /// <inheritdoc />
        public override bool CanWrite => false;

        /// <inheritdoc />
        public override long Length => throw new NotSupportedException();

        /// <inheritdoc />
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

        /// <summary>Gets completed asynchronous reads.</summary>
        internal int ReadCalls { get; private set; }

        /// <summary>Gets consumed source bytes.</summary>
        internal int Consumed { get; private set; }

        /// <inheritdoc />
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            cancellationToken.ThrowIfCancellationRequested();
            await Task.Yield();
            var count = Math.Min(FragmentSize, Math.Min(buffer.Length, bytes.Length - Consumed));
            bytes.AsMemory(Consumed, count).CopyTo(buffer);
            Consumed += count;
            ReadCalls++;
            return count;
        }

        /// <inheritdoc />
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        /// <inheritdoc />
        public override void Flush() => throw new NotSupportedException();

        /// <inheritdoc />
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        /// <inheritdoc />
        public override void SetLength(long value) => throw new NotSupportedException();

        /// <inheritdoc />
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        /// <inheritdoc />
        protected override void Dispose(bool disposing)
        {
            _disposed = true;
            base.Dispose(disposing);
        }
    }
}
