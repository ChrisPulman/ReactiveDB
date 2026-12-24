// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;

namespace ReactiveDB.Tests;

/// <summary>Exercises cumulative decoded byte limits on compressed IPC batches.</summary>
public sealed class ArrowZstdLimitTests
{
    /// <summary>Rows in the writer's first batch.</summary>
    private const int FirstBatchRows = 4096;

    /// <summary>Rows across both batches.</summary>
    private const int Rows = FirstBatchRows + 1;

    /// <summary>Number of batches produced by the fixture.</summary>
    private const int BatchCount = 2;

    /// <summary>Number of framed messages through the final batch.</summary>
    private const int MessageCount = 3;

    /// <summary>Number of buffers in a fixed-width column.</summary>
    private const int ColumnBuffers = 2;

    /// <summary>Unpadded data bytes; neither batch needs a validity bitmap.</summary>
    private const long DecodedBytes = Rows * sizeof(int);

    /// <summary>Length of the continuation marker and metadata length prefix.</summary>
    private const int PrefixBytes = 8;

    /// <summary>Leading padded magic in an IPC file.</summary>
    private const int FileHeaderBytes = 8;

    /// <summary>Message header table field index.</summary>
    private const int HeaderField = 2;

    /// <summary>Message body length field index.</summary>
    private const int BodyLengthField = 3;

    /// <summary>Record batch buffer vector field index.</summary>
    private const int BuffersField = 2;

    /// <summary>Buffer descriptor width.</summary>
    private const int BufferDescriptorBytes = 16;

    /// <summary>Uncompressed-buffer marker in a compressed batch.</summary>
    private const long UncompressedMarker = -1;

    /// <summary>Tests the inclusive budget and the cumulative shortfall for both codecs and IPC formats.</summary>
    /// <param name="file">Whether to write an IPC file.</param>
    /// <param name="lz4">Whether to use LZ4 compression.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(false, false)]
    [Arguments(true, false)]
    [Arguments(false, true)]
    [Arguments(true, true)]
    public async Task CountsDecodedBuffersAcrossBatches(bool file, bool lz4)
    {
        await using var output = new MemoryStream();
        var rows = new List<IReadOnlyDictionary<string, object?>>(Rows);
        for (var row = 0; row < Rows; row++)
        {
            rows.Add(new Dictionary<string, object?> { ["value"] = 0 });
        }

        var schema = new Dictionary<string, Type> { ["value"] = typeof(int) };
        if (lz4 && file)
        {
            _ = await ArrowIpc.WriteLz4FileAsync(rows.ToAsyncEnumerable(), schema, output, CancellationToken.None);
        }
        else if (lz4)
        {
            _ = await ArrowIpc.WriteLz4StreamAsync(rows.ToAsyncEnumerable(), schema, output, CancellationToken.None);
        }
        else if (file)
        {
            _ = await ArrowIpc.WriteZstdFileAsync(rows.ToAsyncEnumerable(), schema, output, CancellationToken.None);
        }
        else
        {
            _ = await ArrowIpc.WriteZstdStreamAsync(rows.ToAsyncEnumerable(), schema, output, CancellationToken.None);
        }

        await AssertFallbackAsync(output.ToArray(), file);
        var exact = new ArrowReadLimits(output.Length, Rows, Rows, DecodedBytes);
        output.Position = 0;
        var batches = await ReadBatches(output, exact, file).ToArrayAsync();
        await Assert.That(batches.Length).IsEqualTo(BatchCount);
        await Assert.That(batches[0].Length).IsEqualTo(FirstBatchRows);
        await Assert.That(batches[1].Length).IsEqualTo(1);
        await Assert.That(batches[1].GetValue(0, 0)).IsEqualTo(0);

        output.Position = 0;
        var shortLimit = new ArrowReadLimits(output.Length, Rows, Rows, DecodedBytes - 1);
        await using var iterator = ReadBatches(output, shortLimit, file).GetAsyncEnumerator();
        await Assert.That(await iterator.MoveNextAsync()).IsTrue();
        await Assert.That(iterator.Current.Length).IsEqualTo(FirstBatchRows);
        await Assert.That(async () => await iterator.MoveNextAsync()).Throws<InvalidDataException>();
    }

    /// <summary>Requires a positive decoded byte allowance when specified.</summary>
    /// <param name="limit">Invalid decoded allowance.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(0L)]
    [Arguments(-1L)]
    public async Task RejectsNonpositiveDecodedLimit(long limit) =>
        await Assert.That(() => new ArrowReadLimits(1, 1, 1, limit)).Throws<ArgumentOutOfRangeException>();

    /// <summary>Opens the matching limited batch reader.</summary>
    /// <param name="source">Encoded input.</param>
    /// <param name="limits">Read limits.</param>
    /// <param name="file">Whether input is an IPC file.</param>
    /// <returns>Decoded batches.</returns>
    private static IAsyncEnumerable<ArrowManagedBatch> ReadBatches(Stream source, ArrowReadLimits limits, bool file) =>
        file ? ArrowIpc.ReadFileBatchesAsync(source, limits, CancellationToken.None) : ArrowIpc.ReadBatchesAsync(source, limits, CancellationToken.None);

    /// <summary>Checks that the final data buffer uses the uncompressed fallback and has no validity buffer.</summary>
    /// <param name="bytes">Encoded IPC data.</param>
    /// <param name="file">Whether the data starts with file magic.</param>
    /// <returns>Assertion completion.</returns>
    private static async Task AssertFallbackAsync(byte[] bytes, bool file)
    {
        var position = file ? FileHeaderBytes : 0;
        for (var message = 0; message < MessageCount; message++)
        {
            var metadataLength = BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(position + sizeof(int)));
            var metadata = bytes.AsSpan(position + PrefixBytes, metadataLength).ToArray();
            var root = ArrowFlatTable.Root(metadata);
            var body = position + PrefixBytes + metadataLength;
            if (message == MessageCount - 1)
            {
                var batch = root.ReadTable(HeaderField)!.Value;
                var (buffers, count) = batch.ReadVector(BuffersField, BufferDescriptorBytes);
                await Assert.That(count).IsEqualTo(ColumnBuffers);
                await Assert.That(batch.ReadInlineInt64(buffers + sizeof(long))).IsEqualTo(0L);
                var dataOffset = batch.ReadInlineInt64(buffers + BufferDescriptorBytes);
                var dataLength = batch.ReadInlineInt64(buffers + BufferDescriptorBytes + sizeof(long));
                await Assert.That(dataLength).IsEqualTo((long)(sizeof(long) + sizeof(int)));
                await Assert.That(BinaryPrimitives.ReadInt64LittleEndian(bytes.AsSpan(body + checked((int)dataOffset)))).IsEqualTo(UncompressedMarker);
            }

            position = checked(body + (int)root.ReadInt64(BodyLengthField));
        }
    }
}
