// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks stream lifetimes while applying Iceberg position deletes.</summary>
public sealed class IcebergPositionLifetimeTests
{
    /// <summary>Position-delete file resolver key.</summary>
    private const string PositionsPath = "positions";

    /// <summary>Stopping after a row closes every stream opened for the snapshot.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EarlyBreakDisposesAllOpenedStreams()
    {
        var resolver = new RecordingResolver(await IcebergPositionFixture.CreateAsync());
        await using (var cursor = IcebergTable.ReadAsync(IcebergPositionFixture.Snapshot, resolver.OpenAsync, CancellationToken.None).GetAsyncEnumerator())
        {
            await Assert.That(await cursor.MoveNextAsync()).IsTrue();
            await Assert.That(cursor.Current.ContainsKey("id")).IsTrue();
        }

        await Assert.That(resolver.Paths.Contains(PositionsPath)).IsTrue();
        await Assert.That(resolver.Paths.Contains("data")).IsTrue();
        await AssertClosedAsync(resolver);
    }

    /// <summary>Cancellation at the position-delete resolver stops before data is opened.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CancellationOpeningPositionsDisposesMetadata()
    {
        using var cancellation = new CancellationTokenSource();
        var resolver = new RecordingResolver(await IcebergPositionFixture.CreateAsync(), cancellation: cancellation);
        await using var cursor = IcebergTable.ReadAsync(IcebergPositionFixture.Snapshot, resolver.OpenAsync, cancellation.Token).GetAsyncEnumerator();

        await Assert.That(async () => await cursor.MoveNextAsync()).Throws<OperationCanceledException>();
        await Assert.That(resolver.Paths.Contains(PositionsPath)).IsTrue();
        await Assert.That(resolver.CancelledTokenObserved).IsTrue();
        await Assert.That(resolver.Paths.Contains("data")).IsFalse();
        await AssertClosedAsync(resolver);
    }

    /// <summary>A failure opening position deletes propagates before data is opened.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task PositionOpenFailureDisposesMetadataWithoutOpeningData()
    {
        var resolver = new RecordingResolver(await IcebergPositionFixture.CreateAsync(), failPositions: true);
        await using var cursor = IcebergTable.ReadAsync(IcebergPositionFixture.Snapshot, resolver.OpenAsync, CancellationToken.None).GetAsyncEnumerator();

        await Assert.That(async () => await cursor.MoveNextAsync()).Throws<IOException>();
        await Assert.That(resolver.Paths.Contains(PositionsPath)).IsTrue();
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

    /// <summary>Opens tracked streams and optionally fails at the position-delete file.</summary>
    /// <param name="files">Fixture contents by path.</param>
    /// <param name="cancellation">Source to cancel when position deletes are opened.</param>
    /// <param name="failPositions">Whether to throw when position deletes are opened.</param>
    private sealed class RecordingResolver(Dictionary<string, byte[]> files, CancellationTokenSource? cancellation = null, bool failPositions = false)
    {
        /// <summary>Gets attempted resolver paths.</summary>
        internal List<string> Paths { get; } = [];

        /// <summary>Gets successfully opened streams.</summary>
        internal List<TrackedStream> Streams { get; } = [];

        /// <summary>Gets whether the position resolver saw the canceled token.</summary>
        internal bool CancelledTokenObserved { get; private set; }

        /// <summary>Resolves an Iceberg path to its tracked stream.</summary>
        /// <param name="path">Path requested by the reader.</param>
        /// <param name="token">Cancellation signal supplied by the reader.</param>
        /// <returns>The requested stream.</returns>
        /// <exception cref="IOException">Opening the position-delete file failed.</exception>
        /// <exception cref="OperationCanceledException">The supplied token was canceled.</exception>
        internal async ValueTask<Stream> OpenAsync(string path, CancellationToken token)
        {
            Paths.Add(path);
            if (path == PositionsPath)
            {
                if (cancellation is not null)
                {
                    await cancellation.CancelAsync();
                    CancelledTokenObserved = token.IsCancellationRequested;
                    token.ThrowIfCancellationRequested();
                }

                if (failPositions)
                {
                    throw new IOException("Cannot read position deletes.");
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
