// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks cancellation before resolution and during Avro-backed Iceberg row streaming.</summary>
public sealed class IcebergDataCancellationTests
{
    /// <summary>First data resolver key.</summary>
    private const string First = "first-data";

    /// <summary>Second data resolver key.</summary>
    private const string Second = "second-data";

    /// <summary>Pre-canceled reads do not invoke even a cancellation-ignoring resolver.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task PreCancellationPreventsResolution()
    {
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        var calls = 0;
        await using var iterator = IcebergTable.ReadAsync(IcebergMixedFixture.Snapshot, Resolve, cancellation.Token).GetAsyncEnumerator();
        await Assert.That(async () => await iterator.MoveNextAsync()).Throws<OperationCanceledException>();
        await Assert.That(calls).IsEqualTo(0);

        ValueTask<Stream> Resolve(string key, CancellationToken token)
        {
            ArgumentException.ThrowIfNullOrEmpty(key);
            calls++;
            token.ThrowIfCancellationRequested();
            return ValueTask.FromResult<Stream>(new MemoryStream());
        }
    }

    /// <summary>Cancellation stops the current Avro stream before another file is resolved and disposes opened streams.</summary>
    /// <param name="cancelConsumer">Whether to cancel the distinct enumeration token.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task AvroCancellationDoesNotResolveNextFile(bool cancelConsumer)
    {
        var payload = await IcebergMixedFixture.AvroAsync(AvroCodec.None);
        const long count = 2;
        var files = await IcebergMixedFixture.FilesAsync((First, "AVRO", payload, count), (Second, "avro", payload, count));
        var paths = new List<string>();
        var streams = new List<MemoryStream>();
        using var statement = new CancellationTokenSource();
        using var consumer = new CancellationTokenSource();
        var query = IcebergTable.ReadAsync(IcebergMixedFixture.Snapshot, Resolve, statement.Token);
        await using (var iterator = query.WithCancellation(consumer.Token).GetAsyncEnumerator())
        {
            await Assert.That(await iterator.MoveNextAsync()).IsTrue();
            await Assert.That(iterator.Current["v"]).IsEqualTo(1);
            await (cancelConsumer ? consumer : statement).CancelAsync();
            await Assert.That(async () => await iterator.MoveNextAsync()).Throws<OperationCanceledException>();
        }

        await Assert.That(paths.Contains(First)).IsTrue();
        await Assert.That(paths.Contains(Second)).IsFalse();
        foreach (var stream in streams)
        {
            await Assert.That(stream.CanRead).IsFalse();
        }

        ValueTask<Stream> Resolve(string key, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            paths.Add(key);
            var stream = new MemoryStream(files[key], false);
            streams.Add(stream);
            return ValueTask.FromResult<Stream>(stream);
        }
    }
}
