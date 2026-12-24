// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;

namespace ReactiveDB.Tests;

/// <summary>Exercises compressed export of managed views over independent Arrow data.</summary>
public sealed class ArrowZstdExportTests
{
    /// <summary>Independent multi-batch primitive fixture.</summary>
    private const string Fixture = "primitives.arrows";

    /// <summary>First retained row of the first fixture batch.</summary>
    private const int SliceStart = 1;

    /// <summary>Number of retained rows.</summary>
    private const int SliceLength = 2;

    /// <summary>Bytes in an encapsulated message prefix or padded file magic.</summary>
    private const int FramePrefixSize = 8;

    /// <summary>Message header type field.</summary>
    private const int HeaderTypeField = 1;

    /// <summary>Message header table field.</summary>
    private const int HeaderField = 2;

    /// <summary>Record batch compression field.</summary>
    private const int CompressionField = 3;

    /// <summary>Record batch message union value.</summary>
    private const byte RecordBatchType = 3;

    /// <summary>Arrow body-compression Zstandard codec identifier.</summary>
    private const byte ZstdCodec = 1;

    /// <summary>Arrow per-buffer body compression method identifier.</summary>
    private const byte BufferMethod = 0;

    /// <summary>Round trips a nonzero slice and confirms the batch declares Zstandard compression.</summary>
    /// <param name="file">Whether to use file framing.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task RoundTripsNonzeroSlice(bool file)
    {
        var source = await ReadFixtureAsync();
        var slice = source.Slice(SliceStart, SliceLength);
        await using var output = new MemoryStream();
        await Assert.That(await ExportAsync(slice, output, file)).IsEqualTo((long)SliceLength);
        await AssertCompressionAsync(output.ToArray(), file);
        output.Position = 0;
        var result = await ImportAsync(output, file).ToArrayAsync();
        await Assert.That(result.Length).IsEqualTo(1);
        await Assert.That(result[0].Length).IsEqualTo(SliceLength);
        await Assert.That(result[0].Fields.SequenceEqual(source.Fields)).IsTrue();
        for (var row = 0; row < SliceLength; row++)
        {
            for (var column = 0; column < source.ColumnCount; column++)
            {
                await Assert.That(result[0].GetValue(row, column)).IsEqualTo(source.GetValue(row + SliceStart, column));
            }
        }

        await Assert.That(output.CanWrite).IsTrue();
    }

    /// <summary>Round trips an empty view while preserving its schema and compression metadata.</summary>
    /// <param name="file">Whether to use file framing.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task RoundTripsEmptySlice(bool file)
    {
        var source = await ReadFixtureAsync();
        await using var output = new MemoryStream();
        await Assert.That(await ExportAsync(source.Slice(source.Length, 0), output, file)).IsEqualTo(0L);
        await AssertCompressionAsync(output.ToArray(), file);
        output.Position = 0;
        var result = await ImportAsync(output, file).ToArrayAsync();
        await Assert.That(result.Length).IsEqualTo(1);
        await Assert.That(result[0].Length).IsEqualTo(0);
        await Assert.That(result[0].Fields.SequenceEqual(source.Fields)).IsTrue();
    }

    /// <summary>Reads the first batch from an independently generated stream.</summary>
    /// <returns>The retained managed batch.</returns>
    private static async Task<ArrowManagedBatch> ReadFixtureAsync()
    {
        await using var input = new MemoryStream(await ArrowIpcTests.ReadFixtureAsync(Fixture));
        return await ArrowIpc.ReadBatchesAsync(input, CancellationToken.None).FirstAsync();
    }

    /// <summary>Writes the selected view with the requested framing.</summary>
    /// <param name="batch">Managed input view.</param>
    /// <param name="output">Caller-owned destination.</param>
    /// <param name="file">Whether to use file framing.</param>
    /// <returns>The number of exported rows.</returns>
    private static ValueTask<long> ExportAsync(ArrowManagedBatch batch, Stream output, bool file) =>
        file ? ArrowIpc.WriteZstdFileAsync(batch, output, CancellationToken.None) : ArrowIpc.WriteZstdStreamAsync(batch, output, CancellationToken.None);

    /// <summary>Reads batches with the requested framing.</summary>
    /// <param name="input">Caller-owned input.</param>
    /// <param name="file">Whether to use file framing.</param>
    /// <returns>The decoded batches.</returns>
    private static IAsyncEnumerable<ArrowManagedBatch> ImportAsync(Stream input, bool file) =>
        file ? ArrowIpc.ReadFileBatchesAsync(input, CancellationToken.None) : ArrowIpc.ReadBatchesAsync(input, CancellationToken.None);

    /// <summary>Reads the record batch FlatBuffer and verifies its compression declaration.</summary>
    /// <param name="bytes">Complete output bytes.</param>
    /// <param name="file">Whether the output starts with file magic.</param>
    /// <returns>Assertion completion.</returns>
    private static async Task AssertCompressionAsync(byte[] bytes, bool file)
    {
        var schemaOffset = file ? FramePrefixSize : 0;
        var schemaLength = BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(schemaOffset + sizeof(int)));
        var batchOffset = schemaOffset + FramePrefixSize + schemaLength;
        var batchLength = BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(batchOffset + sizeof(int)));
        var message = ArrowFlatTable.Root(bytes.AsSpan(batchOffset + FramePrefixSize, batchLength).ToArray());
        await Assert.That(message.ReadByte(HeaderTypeField)).IsEqualTo(RecordBatchType);
        var batch = message.ReadTable(HeaderField);
        await Assert.That(batch.HasValue).IsTrue();
        var compression = batch!.Value.ReadTable(CompressionField);
        await Assert.That(compression.HasValue).IsTrue();
        await Assert.That(compression!.Value.ReadByte(0)).IsEqualTo(ZstdCodec);
        await Assert.That(compression.Value.ReadByte(1)).IsEqualTo(BufferMethod);
    }
}
