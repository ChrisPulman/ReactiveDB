// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies managed Arrow export with retained slice offsets and validity.</summary>
public sealed class ArrowManagedExportTests
{
    /// <summary>Binary field name.</summary>
    private const string Bytes = "bytes";

    /// <summary>First retained source row.</summary>
    private const int SliceStart = 1;

    /// <summary>Rows retained for export.</summary>
    private const int SliceLength = 3;

    /// <summary>Index of the binary field.</summary>
    private const int BinaryColumn = 2;

    /// <summary>Index of the last retained row.</summary>
    private const int LastRow = 2;

    /// <summary>Binary payload containing a non-text byte.</summary>
    private static readonly byte[] Payload = [byte.MaxValue];

    /// <summary>Preserves nulls, false values, empty values and nonempty values in a nonzero slice.</summary>
    /// <param name="file">Whether to export an IPC file.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task RoundTripsNonzeroSlice(bool file)
    {
        var source = await CreateBatchAsync();
        var slice = source.Slice(SliceStart, SliceLength);
        await using var destination = new MemoryStream();
        await Assert.That(await ExportAsync(slice, destination, file, CancellationToken.None)).IsEqualTo((long)SliceLength);
        destination.Position = 0;
        var batches = await ImportAsync(destination, file).ToArrayAsync();
        await Assert.That(batches.Length).IsEqualTo(1);
        var result = batches[0];
        await Assert.That(result.Length).IsEqualTo(SliceLength);
        await Assert.That(result.Fields.SequenceEqual(source.Fields)).IsTrue();
        await Assert.That(result.GetValue(0, 0)).IsNull();
        await Assert.That(result.GetValue(0, 1)).IsNull();
        await Assert.That(result.GetValue(0, BinaryColumn)).IsNull();
        await Assert.That((bool)result.GetValue(1, 0)!).IsFalse();
        await Assert.That(result.GetValue(1, 1)).IsEqualTo(string.Empty);
        await Assert.That((byte[])result.GetValue(1, BinaryColumn)!).IsEmpty();
        await Assert.That((bool)result.GetValue(LastRow, 0)!).IsTrue();
        await Assert.That(result.GetValue(LastRow, 1)).IsEqualTo("value");
        await Assert.That(((byte[])result.GetValue(LastRow, BinaryColumn)!).SequenceEqual(Payload)).IsTrue();
        await Assert.That(destination.CanWrite).IsTrue();
    }

    /// <summary>Retains a single zero-length batch and its schema when exporting an empty slice.</summary>
    /// <param name="file">Whether to export an IPC file.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task RoundTripsEmptySlice(bool file)
    {
        var source = await CreateBatchAsync();
        await using var destination = new MemoryStream();
        await Assert.That(await ExportAsync(source.Slice(source.Length, 0), destination, file, CancellationToken.None)).IsEqualTo(0L);
        destination.Position = 0;
        var batches = await ImportAsync(destination, file).ToArrayAsync();
        await Assert.That(batches.Length).IsEqualTo(1);
        await Assert.That(batches[0].Length).IsEqualTo(0);
        await Assert.That(batches[0].ColumnCount).IsEqualTo(source.ColumnCount);
        await Assert.That(batches[0].GetName(BinaryColumn)).IsEqualTo(Bytes);
    }

    /// <summary>Rejects invalid arguments and observes cancellation before export.</summary>
    /// <param name="file">Whether to export an IPC file.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task ValidatesExportArguments(bool file)
    {
        var source = await CreateBatchAsync();
        await using var destination = new MemoryStream();
        await using var readOnly = new MemoryStream([], false);
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        await Assert.That(async () => await ExportAsync(source, destination, file, cancellation.Token)).Throws<OperationCanceledException>();
        await Assert.That(destination.Length).IsEqualTo(0L);
        await Assert.That(async () => await ExportAsync(source, readOnly, file, CancellationToken.None)).Throws<ArgumentException>();
        await Assert.That(async () => await ExportAsync(source, null!, file, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(async () => await ExportAsync(null!, destination, file, CancellationToken.None)).Throws<ArgumentNullException>();
    }

    /// <summary>Splits a larger input window without dropping, duplicating or shifting values.</summary>
    /// <param name="file">Whether to include file framing.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task ChunkBoundary(bool file)
    {
        const int chunk = 4096;
        const int batches = 2;
        const int inputCount = chunk + batches;
        var body = new byte[sizeof(int) * inputCount];
        for (var index = 0; index < inputCount; index++)
        {
            System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(body.AsSpan(index * sizeof(int)), index);
        }

        var header = ArrowFlatBuilder.Batch(inputCount, [inputCount, 0], [0, 0, 0, body.Length]);
        await using var input = new MemoryStream(ArrowFlatBuilder.IntStream(false, header, body));
        var source = await ArrowIpc.ReadBatchesAsync(input, CancellationToken.None).SingleAsync();
        await using var destination = new MemoryStream();
        var written = await ExportAsync(source.Slice(1, chunk + 1), destination, file, CancellationToken.None);
        await Assert.That(written).IsEqualTo(chunk + 1L);
        destination.Position = 0;
        var result = await ImportAsync(destination, file).ToArrayAsync();
        await Assert.That(result.Length).IsEqualTo(batches);
        await Assert.That(result[0].Length).IsEqualTo(chunk);
        await Assert.That(result[1].Length).IsEqualTo(1);
        await Assert.That(result[0].GetValue(0, 0)).IsEqualTo(1);
        await Assert.That(result[0].GetValue(chunk - 1, 0)).IsEqualTo(chunk);
        await Assert.That(result[1].GetValue(0, 0)).IsEqualTo(chunk + 1);
        await Assert.That(result[1].Fields.SequenceEqual(source.Fields)).IsTrue();
    }

    /// <summary>Creates typed source storage through the public stream importer.</summary>
    /// <returns>The decoded source batch.</returns>
    private static async Task<ArrowManagedBatch> CreateBatchAsync()
    {
        IReadOnlyDictionary<string, Type> schema = new Dictionary<string, Type> { ["flag"] = typeof(bool), ["text"] = typeof(string), [Bytes] = typeof(byte[]) };
        IReadOnlyDictionary<string, object?>[] rows =
        [
            new Dictionary<string, object?> { ["flag"] = true, ["text"] = "prefix", [Bytes] = Payload },
            new Dictionary<string, object?> { ["flag"] = null, ["text"] = null, [Bytes] = null },
            new Dictionary<string, object?> { ["flag"] = false, ["text"] = string.Empty, [Bytes] = Array.Empty<byte>() },
            new Dictionary<string, object?> { ["flag"] = true, ["text"] = "value", [Bytes] = Payload },
        ];
        await using var stream = new MemoryStream();
        _ = await ArrowIpc.WriteStreamAsync(rows.ToAsyncEnumerable(), schema, stream, CancellationToken.None);
        stream.Position = 0;
        return (await ArrowIpc.ReadBatchesAsync(stream, CancellationToken.None).ToArrayAsync())[0];
    }

    /// <summary>Dispatches export while preserving its row-count return value.</summary>
    /// <param name="batch">The source window.</param>
    /// <param name="destination">The output stream.</param>
    /// <param name="file">Whether to write file framing.</param>
    /// <param name="cancellationToken">Cancellation signal.</param>
    /// <returns>The number of exported rows.</returns>
    private static ValueTask<long> ExportAsync(ArrowManagedBatch batch, Stream destination, bool file, CancellationToken cancellationToken) =>
        file ? ArrowIpc.WriteFileAsync(batch, destination, cancellationToken) : ArrowIpc.WriteStreamAsync(batch, destination, cancellationToken);

    /// <summary>Dispatches managed batch import.</summary>
    /// <param name="source">The input stream.</param>
    /// <param name="file">Whether to read file framing.</param>
    /// <returns>The imported batches.</returns>
    private static IAsyncEnumerable<ArrowManagedBatch> ImportAsync(Stream source, bool file) =>
        file ? ArrowIpc.ReadFileBatchesAsync(source, CancellationToken.None) : ArrowIpc.ReadBatchesAsync(source, CancellationToken.None);
}
