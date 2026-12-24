// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks resolved Avro stream ownership, codecs and cancellation.</summary>
public sealed class AvroResolvedStreamTests
{
    /// <summary>Writer record with an integer member.</summary>
    private const string Writer = """{"type":"record","name":"Data","fields":[{"name":"v","type":"int"}]}""";

    /// <summary>Reader promotes the member to a long.</summary>
    private const string Reader = """{"type":"record","name":"Data","fields":[{"name":"v","type":"long"}]}""";

    /// <summary>Member name.</summary>
    private const string ValueColumn = "v";

    /// <summary>Number of records and one-record blocks.</summary>
    private const int RowCount = 3;

    /// <summary>Resolution traverses all codecs and block boundaries without closing the caller stream.</summary>
    /// <param name="codec">Block codec.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(AvroCodec.None)]
    [Arguments(AvroCodec.Deflate)]
    [Arguments(AvroCodec.Snappy)]
    [Arguments(AvroCodec.Zstandard)]
    public async Task CodecsResolveAndLeaveSourceOpen(AvroCodec codec)
    {
        await using var stream = new MemoryStream();
        await AvroFile.WriteAsync(stream, Writer, Rows(), codec, 1, CancellationToken.None);
        stream.Position = 0;
        var rows = await AvroFile.ReadResolvedAsync(stream, Reader, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(RowCount);
        for (var index = 0; index < rows.Length; index++)
        {
            await Assert.That(rows[index][ValueColumn]).IsEqualTo((long)index);
        }

        await Assert.That(stream.CanRead).IsTrue();
        stream.Position = 0;
        var physical = await AvroFile.ReadAsync(stream).ToArrayAsync();
        await Assert.That(physical.Length).IsEqualTo(RowCount);
        await Assert.That(physical[0][ValueColumn]).IsEqualTo(0);
        stream.Position = 0;
        await using (var cursor = AvroFile.ReadResolvedAsync(stream, Reader).GetAsyncEnumerator())
        {
            await Assert.That(await cursor.MoveNextAsync()).IsTrue();
        }

        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>Cancellation before and during record traversal preserves source ownership.</summary>
    /// <param name="before">Whether cancellation precedes the first read.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task CancellationLeavesSourceOpen(bool before)
    {
        await using var stream = new MemoryStream();
        await AvroFile.WriteAsync(stream, Writer, Rows(), AvroCodec.None, 1, CancellationToken.None);
        stream.Position = 0;
        using var cancellation = new CancellationTokenSource();
        if (before)
        {
            await cancellation.CancelAsync();
        }

        await using (var cursor = AvroFile.ReadResolvedAsync(stream, Reader, cancellation.Token).GetAsyncEnumerator())
        {
            if (!before)
            {
                await Assert.That(await cursor.MoveNextAsync()).IsTrue();
                await cancellation.CancelAsync();
            }

            await Assert.That(async () => await cursor.MoveNextAsync()).Throws<OperationCanceledException>();
        }

        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>Required arguments fail without acquiring or closing a caller stream.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task NullArgumentsAreRejected()
    {
        await Assert.That(static async () => await AvroFile.ReadResolvedAsync(null!, Reader).ToArrayAsync()).Throws<ArgumentNullException>();
        await using var stream = new MemoryStream();
        await Assert.That(async () => await AvroFile.ReadResolvedAsync(stream, null!).ToArrayAsync()).Throws<ArgumentNullException>();
        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>Supplies distinct integer records.</summary>
    /// <returns>Records.</returns>
    private static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> Rows()
    {
        await Task.CompletedTask;
        for (var index = 0; index < RowCount; index++)
        {
            yield return new Dictionary<string, object?> { [ValueColumn] = index };
        }
    }
}
