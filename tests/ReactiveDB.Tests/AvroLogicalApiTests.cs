// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks logical Avro API validation and caller-owned stream lifetimes.</summary>
public sealed class AvroLogicalApiTests
{
    /// <summary>Record schema whose encoded records have zero bytes.</summary>
    private const string EmptySchema = """{"type":"record","name":"Empty","fields":[]}""";

    /// <summary>One record per block.</summary>
    private const int BlockSize = 1;

    /// <summary>Number of empty records crossing block boundaries.</summary>
    private const int RecordCount = 3;

    /// <summary>Unsupported codec enum value.</summary>
    private const int InvalidCodec = 99;

    /// <summary>Zero-byte records and empty containers work with each codec and leave streams open.</summary>
    /// <param name="codec">Container codec.</param>
    /// <param name="count">Number of empty records.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(AvroCodec.None, 0)]
    [Arguments(AvroCodec.None, RecordCount)]
    [Arguments(AvroCodec.Deflate, RecordCount)]
    [Arguments(AvroCodec.Snappy, RecordCount)]
    [Arguments(AvroCodec.Zstandard, RecordCount)]
    public async Task EmptyRecordsRoundTripAndLeaveStreamOpen(AvroCodec codec, int count)
    {
        await using var stream = new MemoryStream();
        await AvroFile.WriteLogicalAsync(stream, EmptySchema, Records(count), codec, BlockSize, CancellationToken.None);
        await Assert.That(stream.CanWrite).IsTrue();
        stream.Position = 0;
        var logical = await AvroFile.ReadLogicalAsync(stream, CancellationToken.None).ToArrayAsync();
        await Assert.That(logical.Length).IsEqualTo(count);
        foreach (var row in logical)
        {
            await Assert.That(row.Count).IsEqualTo(0);
        }

        await Assert.That(stream.CanRead).IsTrue();
        stream.Position = 0;
        var physical = await AvroFile.ReadAsync(stream, CancellationToken.None).ToArrayAsync();
        await Assert.That(physical.Length).IsEqualTo(count);
    }

    /// <summary>Missing inputs are rejected through the logical API.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task NullArgumentsAreRejected()
    {
        await using var stream = new MemoryStream();
        await Assert.That(static async () => await AvroFile.ReadLogicalAsync(null!, CancellationToken.None).ToArrayAsync()).Throws<ArgumentNullException>();
        await Assert.That(static async () => await AvroFile.WriteLogicalAsync(null!, EmptySchema, Records(0), AvroCodec.None, BlockSize, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(async () => await AvroFile.WriteLogicalAsync(stream, null!, Records(0), AvroCodec.None, BlockSize, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(async () => await AvroFile.WriteLogicalAsync(stream, EmptySchema, null!, AvroCodec.None, BlockSize, CancellationToken.None)).Throws<ArgumentNullException>();
    }

    /// <summary>Invalid block capacities fail before record enumeration.</summary>
    /// <param name="count">Requested block capacity.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(-1)]
    [Arguments(1_000_001)]
    public async Task InvalidBlockSizeIsRejected(int count)
    {
        await using var stream = new MemoryStream();
        await Assert.That(async () => await AvroFile.WriteLogicalAsync(stream, EmptySchema, Records(0), AvroCodec.None, count, CancellationToken.None)).Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>Unsupported codec values are rejected without closing the destination.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task InvalidCodecIsRejected()
    {
        await using var stream = new MemoryStream();
        await Assert.That(
            async () => await AvroFile.WriteLogicalAsync(stream, EmptySchema, Records(0), (AvroCodec)InvalidCodec, BlockSize, CancellationToken.None))
            .Throws<ArgumentOutOfRangeException>();
        await Assert.That(stream.CanWrite).IsTrue();
    }

    /// <summary>Pre-canceled reads and writes preserve ownership of their streams.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task CancellationLeavesStreamsOpen()
    {
        await using var stream = new MemoryStream();
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        await Assert.That(async () => await AvroFile.WriteLogicalAsync(stream, EmptySchema, Records(RecordCount), AvroCodec.None, BlockSize, cancellation.Token)).Throws<OperationCanceledException>();
        await AvroFile.WriteAsync(stream, EmptySchema, Records(RecordCount));
        stream.Position = 0;
        await Assert.That(async () => await AvroFile.ReadLogicalAsync(stream, cancellation.Token).ToArrayAsync()).Throws<OperationCanceledException>();
        await Assert.That(stream.CanRead).IsTrue();
        await Assert.That(stream.CanWrite).IsTrue();
    }

    /// <summary>Produces zero-byte records without performing I/O.</summary>
    /// <param name="count">Number of records.</param>
    /// <returns>Empty record sequence.</returns>
    private static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> Records(int count)
    {
        await Task.CompletedTask;
        for (var index = 0; index < count; index++)
        {
            yield return new Dictionary<string, object?>();
        }
    }
}
