// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks cancellation and stream lifetimes while applying equality deletes.</summary>
public sealed class IcebergEqualityCancellationTests
{
    /// <summary>Equality-delete file resolver key.</summary>
    private const string KeysPath = "keys";

    /// <summary>Stopping after a survivor closes every opened stream.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EarlyBreakDisposesAllOpenedStreams()
    {
        var resolver = new RecordingResolver(await IcebergEqualityFixture.CreateAsync());
        await using (var cursor = IcebergTable.ReadAsync(IcebergMixedFixture.Snapshot, resolver.OpenAsync, IcebergEqualityFixture.Resolve, CancellationToken.None).GetAsyncEnumerator())
        {
            await Assert.That(await cursor.MoveNextAsync()).IsTrue();
            const int survivor = 2;
            await Assert.That(cursor.Current["id"]).IsEqualTo(survivor);
        }

        await Assert.That(resolver.Paths.Contains(KeysPath)).IsTrue();
        await Assert.That(resolver.Paths.Contains("data")).IsTrue();
        await AssertClosedAsync(resolver);
    }

    /// <summary>Cancellation at the equality-delete resolver closes metadata streams.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CancellationOpeningKeysDisposesMetadata()
    {
        using var cancellation = new CancellationTokenSource();
        var resolver = new RecordingResolver(await IcebergEqualityFixture.CreateAsync(), cancellation: cancellation);
        await using var cursor = IcebergTable.ReadAsync(IcebergMixedFixture.Snapshot, resolver.OpenAsync, IcebergEqualityFixture.Resolve, cancellation.Token).GetAsyncEnumerator();

        await Assert.That(async () => await cursor.MoveNextAsync()).Throws<OperationCanceledException>();
        await Assert.That(resolver.Paths.Contains(KeysPath)).IsTrue();
        await Assert.That(resolver.CancelledTokenObserved).IsTrue();
        await Assert.That(resolver.Paths.Contains("data")).IsFalse();
        await AssertClosedAsync(resolver);
    }

    /// <summary>A failure opening equality deletes propagates and closes metadata streams.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task KeyOpenFailureDisposesMetadataWithoutOpeningData()
    {
        var resolver = new RecordingResolver(await IcebergEqualityFixture.CreateAsync(), failKeys: true);
        await using var cursor = IcebergTable.ReadAsync(IcebergMixedFixture.Snapshot, resolver.OpenAsync, IcebergEqualityFixture.Resolve, CancellationToken.None).GetAsyncEnumerator();

        await Assert.That(async () => await cursor.MoveNextAsync()).Throws<IOException>();
        await Assert.That(resolver.Paths.Contains(KeysPath)).IsTrue();
        await Assert.That(resolver.Paths.Contains("data")).IsFalse();
        await AssertClosedAsync(resolver);
    }

    /// <summary>Checks that every successfully opened stream was disposed.</summary>
    /// <param name="resolver">Resolver that records streams.</param>
    /// <returns>Test completion.</returns>
    private static async Task AssertClosedAsync(RecordingResolver resolver)
    {
        await Assert.That(resolver.Streams.Count).IsGreaterThan(0);
        foreach (var stream in resolver.Streams)
        {
            await Assert.That(stream.Disposed).IsTrue();
        }
    }

    /// <summary>Opens tracked streams and optionally fails at the equality-delete file.</summary>
    /// <param name="files">Fixture contents by path.</param>
    /// <param name="cancellation">Source to cancel when equality deletes are opened.</param>
    /// <param name="failKeys">Whether to throw when equality deletes are opened.</param>
    private sealed class RecordingResolver(Dictionary<string, byte[]> files, CancellationTokenSource? cancellation = null, bool failKeys = false)
    {
        /// <summary>Gets attempted resolver paths.</summary>
        internal List<string> Paths { get; } = [];

        /// <summary>Gets successfully opened streams.</summary>
        internal List<TrackedStream> Streams { get; } = [];

        /// <summary>Gets whether the key resolver saw the canceled token.</summary>
        internal bool CancelledTokenObserved { get; private set; }

        /// <summary>Resolves an Iceberg path to its tracked stream.</summary>
        /// <param name="path">Path requested by the reader.</param>
        /// <param name="token">Cancellation signal supplied by the reader.</param>
        /// <returns>The requested stream.</returns>
        /// <exception cref="IOException">Opening the equality-delete file failed.</exception>
        /// <exception cref="OperationCanceledException">The supplied token was canceled.</exception>
        internal async ValueTask<Stream> OpenAsync(string path, CancellationToken token)
        {
            Paths.Add(path);
            if (path == KeysPath)
            {
                if (cancellation is not null)
                {
                    await cancellation.CancelAsync();
                    CancelledTokenObserved = token.IsCancellationRequested;
                    token.ThrowIfCancellationRequested();
                }

                if (failKeys)
                {
                    throw new IOException("Cannot read equality deletes.");
                }
            }

            token.ThrowIfCancellationRequested();
            var stream = new TrackedStream(files[path]);
            Streams.Add(stream);
            return stream;
        }
    }

    /// <summary>Records synchronous and asynchronous disposal.</summary>
    /// <param name="bytes">Stream contents.</param>
    private sealed class TrackedStream(byte[] bytes) : MemoryStream(bytes, writable: false)
    {
        /// <summary>Gets whether the stream was disposed.</summary>
        internal bool Disposed { get; private set; }

        /// <inheritdoc/>
        public override ValueTask DisposeAsync()
        {
            Disposed = true;
            return base.DisposeAsync();
        }

        /// <inheritdoc/>
        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                Disposed = true;
            }

            base.Dispose(disposing);
        }
    }
}
