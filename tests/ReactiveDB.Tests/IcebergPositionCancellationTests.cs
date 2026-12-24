// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises combined execution and consumer cancellation in both scan modes.</summary>
public sealed class IcebergPositionCancellationTests
{
    /// <summary>Both enumerators accept distinct execution and consumer tokens.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CombinedTokensPreserveFilteredResults()
    {
        var files = await IcebergPositionFixture.CreateAsync(position: 0);
        const int survivors = 2;
        const long records = 3;
        using var execution = new CancellationTokenSource();
        using var consumer = new CancellationTokenSource();
        var rows = await IcebergMixedFixture.ReadAsync(files, execution.Token).ToArrayAsync(consumer.Token);
        await Assert.That(rows.Length).IsEqualTo(survivors);
        var data = await IcebergMixedFixture.FilesAsync(("live", "AVRO", files["data"], records));
        ValueTask<Stream> Resolve(string path, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            return ValueTask.FromResult<Stream>(new MemoryStream(data[path], writable: false));
        }

        var descriptors = await IcebergTable.ReadDataFilesAsync(IcebergMixedFixture.Snapshot, Resolve, execution.Token).ToArrayAsync(consumer.Token);
        await Assert.That(descriptors.Length).IsEqualTo(1);
    }

    /// <summary>Checks asynchronous resolution and decoding before the first survivor.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SuspendedDeleteReadsPreserveOrder()
    {
        var files = await IcebergPositionFixture.CreateAsync();
        async ValueTask<Stream> Resolve(string path, CancellationToken token)
        {
            await Task.Yield();
            token.ThrowIfCancellationRequested();
            return new DeferredStream(files[path]);
        }

        var rows = await IcebergTable.ReadAsync(IcebergPositionFixture.Snapshot, Resolve, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows[0]["id"]).IsEqualTo(0);
        const int lastId = 2;
        await Assert.That(rows[1]["id"]).IsEqualTo(lastId);
    }

    /// <summary>Provides reads that suspend even when content is resident in memory.</summary>
    /// <param name="bytes">Encoded container.</param>
    private sealed class DeferredStream(byte[] bytes) : MemoryStream(bytes, writable: false)
    {
        /// <inheritdoc/>
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            await Task.Yield();
            return await base.ReadAsync(buffer, cancellationToken);
        }
    }
}
