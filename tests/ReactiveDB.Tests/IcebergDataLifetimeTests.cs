// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks lifetime and lazy opening of Iceberg Avro data streams.</summary>
public sealed class IcebergDataLifetimeTests
{
    /// <summary>First Avro data path.</summary>
    private const string FirstPath = "first.data";

    /// <summary>Later Avro data path with an intentionally unrelated extension.</summary>
    private const string SecondPath = "second.parquet";

    /// <summary>Data file format recorded in the manifest.</summary>
    private const string Format = "AvRo";

    /// <summary>Fixture value field.</summary>
    private const string ValueColumn = "v";

    /// <summary>Two rows are present in each valid fixture data file.</summary>
    private const long RowsPerFile = 2;

    /// <summary>The second value in a fixture data file.</summary>
    private const int SecondValue = 2;

    /// <summary>Disposing a partially consumed reader closes the current data and metadata streams.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EarlyStopDisposesCurrentStream()
    {
        var resolver = await CreateAsync(malformedFirst: false);
        await using var cursor = IcebergTable.ReadAsync(IcebergMixedFixture.Snapshot, resolver.OpenAsync, CancellationToken.None).GetAsyncEnumerator();
        await Assert.That(resolver.Opened.ContainsKey(FirstPath)).IsFalse();
        await Assert.That(await cursor.MoveNextAsync()).IsTrue();
        await Assert.That(cursor.Current[ValueColumn]).IsEqualTo(1);
        await Assert.That(resolver.Opened[FirstPath].Disposed).IsFalse();
        await Assert.That(resolver.Opened.ContainsKey(SecondPath)).IsFalse();
        await cursor.DisposeAsync();
        await Assert.That(resolver.Opened[FirstPath].Disposed).IsTrue();
        await Assert.That(resolver.Opened.ContainsKey(SecondPath)).IsFalse();
        await AssertClosedAsync(resolver);
    }

    /// <summary>Opens each following file only after the current file has completed and closed.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CompletionDisposesBeforeOpeningNextFile()
    {
        var resolver = await CreateAsync(malformedFirst: false);
        await using var cursor = IcebergTable.ReadAsync(IcebergMixedFixture.Snapshot, resolver.OpenAsync, CancellationToken.None).GetAsyncEnumerator();
        await Assert.That(await cursor.MoveNextAsync()).IsTrue();
        await Assert.That(cursor.Current[ValueColumn]).IsEqualTo(1);
        await Assert.That(await cursor.MoveNextAsync()).IsTrue();
        await Assert.That(cursor.Current[ValueColumn]).IsEqualTo(SecondValue);
        await Assert.That(resolver.Opened.ContainsKey(SecondPath)).IsFalse();
        await Assert.That(await cursor.MoveNextAsync()).IsTrue();
        await Assert.That(resolver.Opened[FirstPath].Disposed).IsTrue();
        await Assert.That(resolver.Opened[SecondPath].Disposed).IsFalse();
        await Assert.That(cursor.Current[ValueColumn]).IsEqualTo(1);
        await Assert.That(await cursor.MoveNextAsync()).IsTrue();
        await Assert.That(cursor.Current[ValueColumn]).IsEqualTo(SecondValue);
        await Assert.That(await cursor.MoveNextAsync()).IsFalse();
        await AssertClosedAsync(resolver);
    }

    /// <summary>A malformed data file closes its stream and does not open the next file.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task InvalidDataDisposesCurrentStream()
    {
        var resolver = await CreateAsync(malformedFirst: true);
        await using var cursor = IcebergTable.ReadAsync(IcebergMixedFixture.Snapshot, resolver.OpenAsync, CancellationToken.None).GetAsyncEnumerator();
        await Assert.That(async () => await cursor.MoveNextAsync()).Throws<InvalidDataException>();
        await Assert.That(resolver.Opened[FirstPath].Disposed).IsTrue();
        await Assert.That(resolver.Opened.ContainsKey(SecondPath)).IsFalse();
        await AssertClosedAsync(resolver);
    }

    /// <summary>Creates two manifest entries and a resolver tracking all opened streams.</summary>
    /// <param name="malformedFirst">Whether the first data file has an invalid Avro magic.</param>
    /// <returns>Tracking resolver with independently generated manifest data.</returns>
    private static async Task<RecordingResolver> CreateAsync(bool malformedFirst)
    {
        var valid = await IcebergMixedFixture.AvroAsync(AvroCodec.None);
        var first = malformedFirst ? [0, 0, 0, 0] : valid;
        var files = await IcebergMixedFixture.FilesAsync((FirstPath, Format, first, RowsPerFile), (SecondPath, Format, valid, RowsPerFile));
        return new(files);
    }

    /// <summary>Checks every opened manifest, list and data stream was released.</summary>
    /// <param name="resolver">Provider holding opened streams.</param>
    /// <returns>Test completion.</returns>
    private static async Task AssertClosedAsync(RecordingResolver resolver)
    {
        foreach (var stream in resolver.Opened.Values)
        {
            await Assert.That(stream.Disposed).IsTrue();
        }
    }

    /// <summary>Opens tracked caller-provided files by their manifest paths.</summary>
    /// <param name="files">File contents keyed by path.</param>
    private sealed class RecordingResolver(Dictionary<string, byte[]> files)
    {
        /// <summary>Gets streams opened during enumeration.</summary>
        internal Dictionary<string, TrackedStream> Opened { get; } = [];

        /// <summary>Creates a tracked stream for one requested path.</summary>
        /// <param name="path">Manifest or data path.</param>
        /// <param name="token">Cancellation signal.</param>
        /// <returns>Readable stream.</returns>
        internal ValueTask<Stream> OpenAsync(string path, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            var stream = new TrackedStream(files[path]);
            Opened.Add(path, stream);
            return ValueTask.FromResult<Stream>(stream);
        }
    }

    /// <summary>Records either synchronous or asynchronous disposal.</summary>
    /// <param name="bytes">Readable file contents.</param>
    private sealed class TrackedStream(byte[] bytes) : MemoryStream(bytes, writable: false)
    {
        /// <summary>Gets whether the stream has been disposed.</summary>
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
