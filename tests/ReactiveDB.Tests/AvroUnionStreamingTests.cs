// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks record-boundary cancellation and independent non-seekable union readers.</summary>
public sealed class AvroUnionStreamingTests
{
    /// <summary>General union with three distinct branches.</summary>
    private const string Schema = """{"type":"record","name":"Row","fields":[{"name":"v","type":["int","string","null"]}]}""";

    /// <summary>Record count kept inside one compressed or uncompressed block.</summary>
    private const int RecordCount = 3;

    /// <summary>Explicit null branch index.</summary>
    private const int NullBranch = 2;

    /// <summary>Union field label.</summary>
    private const string Field = "v";

    /// <summary>Cancellation is observed between records already decoded into one block.</summary>
    /// <param name="deflate">Whether the single block is compressed.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task CancellationBetweenUnionRecords(bool deflate)
    {
        var bytes = await ContainerAsync(deflate);
        await using var input = new NonSeekableSource(bytes);
        using var cancellation = new CancellationTokenSource();
        await using (var reader = AvroFile.ReadAsync(input, cancellation.Token).GetAsyncEnumerator())
        {
            await Assert.That(await reader.MoveNextAsync()).IsTrue();
            await Assert.That(reader.Current[Field]).IsEqualTo((object)new AvroUnion(0, 1));
            await cancellation.CancelAsync();
            await Assert.That(async () => await reader.MoveNextAsync()).Throws<OperationCanceledException>();
        }

        await Assert.That(input.CanRead).IsTrue();
        await using var fresh = new NonSeekableSource(bytes);
        var rows = await AvroFile.ReadAsync(fresh, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(RecordCount);
        await Assert.That(rows[1][Field]).IsEqualTo((object)new AvroUnion(1, "text"));
        await Assert.That(rows[NullBranch][Field]).IsEqualTo((object)new AvroUnion(NullBranch, null));
    }

    /// <summary>Independent enumerators do not share active branches or cancellation state.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task IndependentNonSeekableEnumerationsRemainIsolated()
    {
        var bytes = await ContainerAsync(false);
        await using var firstInput = new NonSeekableSource(bytes);
        await using var secondInput = new NonSeekableSource(bytes);
        await using var first = AvroFile.ReadAsync(firstInput).GetAsyncEnumerator();
        await using var second = AvroFile.ReadAsync(secondInput).GetAsyncEnumerator();
        await Assert.That(await first.MoveNextAsync()).IsTrue();
        await Assert.That(await second.MoveNextAsync()).IsTrue();
        await Assert.That(await first.MoveNextAsync()).IsTrue();
        await Assert.That(first.Current[Field]).IsEqualTo((object)new AvroUnion(1, "text"));
        await Assert.That(second.Current[Field]).IsEqualTo((object)new AvroUnion(0, 1));
        await Assert.That(await second.MoveNextAsync()).IsTrue();
        await Assert.That(second.Current[Field]).IsEqualTo(first.Current[Field]);
    }

    /// <summary>Writes all union branches into one block.</summary>
    /// <param name="deflate">Whether to compress the block.</param>
    /// <returns>Owned object-container bytes.</returns>
    private static async Task<byte[]> ContainerAsync(bool deflate)
    {
        await using var stream = new MemoryStream();
        await AvroFile.WriteAsync(stream, Schema, Records(), deflate, RecordCount, CancellationToken.None);
        return stream.ToArray();
    }

    /// <summary>Produces records selecting an integer, text and explicit null branch.</summary>
    /// <returns>Deterministic union records.</returns>
    private static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> Records()
    {
        await Task.CompletedTask;
        yield return new Dictionary<string, object?> { [Field] = new AvroUnion(0, 1) };
        yield return new Dictionary<string, object?> { [Field] = new AvroUnion(1, "text") };
        yield return new Dictionary<string, object?> { [Field] = new AvroUnion(NullBranch, null) };
    }

    /// <summary>Provides readable container bytes without seeking support.</summary>
    /// <param name="bytes">Container bytes.</param>
    private sealed class NonSeekableSource(byte[] bytes) : MemoryStream(bytes, false)
    {
        /// <inheritdoc/>
        public override bool CanSeek => false;

        /// <inheritdoc/>
        public override long Seek(long offset, SeekOrigin loc) => throw new NotSupportedException();
    }
}
