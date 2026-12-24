// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks publication from positioned and failing caller-owned streams.</summary>
public sealed class HttpExportSourceTests
{
    /// <summary>Private source diagnostic that must not escape publication.</summary>
    private const string Secret = "source-secret-signature";

    /// <summary>Publishes only the suffix remaining at the caller's current stream position.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task PublishesFromCurrentPositionAndRetainsSource()
    {
        const int prefixLength = 2;
        const byte secondPrefixByte = 2;
        byte[] expected = [3, 4, 5];
        byte[]? uploaded = null;
        var manifests = 0;
        using var handler = new HttpExportHandler((request, body) =>
        {
            if (request.RequestUri == HttpExportHandler.Data)
            {
                uploaded = body;
            }
            else
            {
                manifests++;
            }

            return HttpExportHandler.Created();
        });
        using var client = HttpFixture.Client(handler);
        await using var source = new MemoryStream([1, secondPrefixByte, .. expected], writable: false);
        source.Position = prefixLength;
        await HttpObject.PublishAsync(client, HttpExportHandler.Data, HttpExportHandler.Manifest, source, expected.Length, CancellationToken.None);
        await Assert.That(uploaded).IsNotNull();
        await Assert.That(uploaded!.AsSpan().SequenceEqual(expected)).IsTrue();
        await Assert.That(manifests).IsEqualTo(1);
        await Assert.That(source.Position).IsEqualTo(source.Length);
        await Assert.That(source.CanRead).IsTrue();
    }

    /// <summary>Sanitizes a source failure after partial progress without publishing a manifest or closing the source.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task SourceFailureDoesNotPublishManifest()
    {
        const int declaredLength = 2;
        var manifests = 0;
        using var handler = new HttpExportHandler((request, _) =>
        {
            if (request.RequestUri == HttpExportHandler.Manifest)
            {
                manifests++;
            }

            return HttpExportHandler.Created();
        });
        using var client = HttpFixture.Client(handler);
        await using var source = new FailingSource();
        var error = await Assert.That(async () => await HttpObject.PublishAsync(
            client,
            HttpExportHandler.Data,
            HttpExportHandler.Manifest,
            source,
            declaredLength,
            CancellationToken.None))
            .Throws<InvalidDataException>();
        await Assert.That(error!.InnerException).IsNull();
        await Assert.That(error.Message.Contains(Secret, StringComparison.Ordinal)).IsFalse();
        await Assert.That(error.ToString().Contains(Secret, StringComparison.Ordinal)).IsFalse();
        await Assert.That(manifests).IsEqualTo(0);
        await Assert.That(source.BytesRead).IsEqualTo(1);
        await Assert.That(source.CanRead).IsTrue();
    }

    /// <summary>Returns one byte and then fails with a private source diagnostic.</summary>
    private sealed class FailingSource : Stream
    {
        /// <summary>Whether the owner disposed this source.</summary>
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

        /// <summary>Gets the bytes returned before the failure.</summary>
        internal int BytesRead { get; private set; }

        /// <inheritdoc />
        public override int Read(byte[] buffer, int offset, int count) => ReadCore(buffer.AsSpan(offset, count));

        /// <inheritdoc />
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return new(ReadCore(buffer.Span));
        }

        /// <inheritdoc />
        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
            ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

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

        /// <summary>Provides partial progress before a deterministic failure.</summary>
        /// <param name="buffer">Requested destination.</param>
        /// <returns>One byte on the first nonempty request.</returns>
        /// <exception cref="IOException">The first byte has already been consumed.</exception>
        private int ReadCore(Span<byte> buffer)
        {
            if (buffer.IsEmpty)
            {
                return 0;
            }

            if (BytesRead != 0)
            {
                throw new IOException(Secret);
            }

            buffer[0] = 1;
            BytesRead++;
            return 1;
        }
    }
}
