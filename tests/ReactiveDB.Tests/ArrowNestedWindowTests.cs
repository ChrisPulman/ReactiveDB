// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;

namespace ReactiveDB.Tests;

/// <summary>Verifies managed export and ownership of nested Arrow windows.</summary>
public sealed class ArrowNestedWindowTests
{
    /// <summary>Nested list field name.</summary>
    private const string Items = "items";

    /// <summary>Nested binary field name.</summary>
    private const string Data = "data";

    /// <summary>Nested large-list field name.</summary>
    private const string Values = "values";

    /// <summary>Fixed-size list field name.</summary>
    private const string Pair = "pair";

    /// <summary>Number of elements in the fixed-size list.</summary>
    private const int PairSize = 2;

    /// <summary>Number of rows in the nonzero source window.</summary>
    private const int WindowLength = 3;

    /// <summary>Index of the final row in the source window.</summary>
    private const int LastWindowRow = 2;

    /// <summary>Original nested binary byte.</summary>
    private const byte OriginalByte = 42;

    /// <summary>Original nested numeric value.</summary>
    private const int OriginalNumber = 17;

    /// <summary>Value outside the start of the selected window.</summary>
    private const int PrefixNumber = 9;

    /// <summary>Value outside the end of the selected window.</summary>
    private const int SuffixNumber = 8;

    /// <summary>Expected nested binary content.</summary>
    private static readonly byte[] ExpectedBytes = [OriginalByte, 0];

    /// <summary>Round trips a nested slice with null, empty, and populated values.</summary>
    /// <param name="file">Whether to use file framing.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task RoundTripsNestedSlice(bool file)
    {
        var source = await CreateBatchAsync();
        var slice = source.Slice(1, WindowLength);
        await using var destination = new MemoryStream();
        await Assert.That(await ExportAsync(slice, destination, file)).IsEqualTo((long)WindowLength);
        await Assert.That(destination.CanWrite).IsTrue();
        destination.Position = 0;
        var result = await ImportAsync(destination, file).SingleAsync();
        await Assert.That(result.Length).IsEqualTo(WindowLength);
        await Assert.That(result.GetName(0)).IsEqualTo(Items);
        await Assert.That(result.GetName(1)).IsEqualTo(Pair);
        await Assert.That(result.GetValue(0, 0)).IsNull();
        await Assert.That(result.GetValue(0, 1)).IsNull();
        await Assert.That((object?[])result.GetValue(1, 0)!).IsEmpty();
        var pair = (object?[])result.GetValue(1, 1)!;
        await Assert.That(pair.Length).IsEqualTo(PairSize);
        await Assert.That(pair[0]).IsEqualTo(1);
        await Assert.That(pair[1]).IsNull();
        var list = (object?[])result.GetValue(LastWindowRow, 0)!;
        await Assert.That(list.Length).IsEqualTo(PairSize);
        await Assert.That(list[1]).IsNull();
        var item = (Dictionary<string, object?>)list[0]!;
        await Assert.That(((byte[])item[Data]!).SequenceEqual(ExpectedBytes)).IsTrue();
        var values = (object?[])item[Values]!;
        await Assert.That(values.Length).IsEqualTo(PairSize);
        await Assert.That(values[0]).IsEqualTo(OriginalNumber);
        await Assert.That(values[1]).IsNull();
        var lastPair = (object?[])result.GetValue(LastWindowRow, 1)!;
        await Assert.That(lastPair.Length).IsEqualTo(PairSize);
        await Assert.That(lastPair[0]).IsNull();
        await Assert.That(lastPair[1]).IsEqualTo(OriginalNumber);
        await Assert.That(destination.CanWrite).IsTrue();
    }

    /// <summary>Preserves the nested schema when exporting an empty slice.</summary>
    /// <param name="file">Whether to use file framing.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task RoundTripsEmptyNestedSlice(bool file)
    {
        var source = await CreateBatchAsync();
        await using var destination = new MemoryStream();
        await Assert.That(await ExportAsync(source.Slice(source.Length, 0), destination, file)).IsEqualTo(0L);
        destination.Position = 0;
        var result = await ImportAsync(destination, file).SingleAsync();
        await Assert.That(result.Length).IsEqualTo(0);
        await Assert.That(result.ColumnCount).IsEqualTo(PairSize);
        await Assert.That(result.GetName(0)).IsEqualTo(Items);
        await Assert.That(result.GetName(1)).IsEqualTo(Pair);
    }

    /// <summary>Mutating returned nested arrays, dictionaries, and binary values cannot alter retained storage.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NestedValuesAreOwnedCopiesAcrossSlices()
    {
        var source = await CreateBatchAsync();
        var slice = source.Slice(1, WindowLength).Slice(LastWindowRow, 1);
        var list = (object?[])slice.GetValue(0, 0)!;
        var item = (Dictionary<string, object?>)list[0]!;
        var bytes = (byte[])item[Data]!;
        var values = (object?[])item[Values]!;
        bytes[0] = 0;
        values[0] = 0;
        item[Data] = null;
        list[0] = null;
        var freshList = (object?[])source.GetValue(WindowLength, 0)!;
        var freshItem = (Dictionary<string, object?>)freshList[0]!;
        await Assert.That(((byte[])freshItem[Data]!)[0]).IsEqualTo(OriginalByte);
        await Assert.That(((object?[])freshItem[Values]!)[0]).IsEqualTo(OriginalNumber);
        await using var destination = new MemoryStream();
        await Assert.That(await ExportAsync(slice, destination, false)).IsEqualTo(1L);
        destination.Position = 0;
        var result = await ImportAsync(destination, false).SingleAsync();
        var exported = (Dictionary<string, object?>)((object?[])result.GetValue(0, 0)!)[0]!;
        await Assert.That(((byte[])exported[Data]!)[0]).IsEqualTo(OriginalByte);
        await Assert.That(((object?[])exported[Values]!)[0]).IsEqualTo(OriginalNumber);
    }

    /// <summary>Round-trips dictionary encoding for a selected nested managed field.</summary>
    /// <param name="file">Whether to use file framing.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task RoundTripsDictionarySelectionOfNestedField(bool file)
    {
        var source = await CreateBatchAsync();
        await using var destination = new MemoryStream();
        var encoding = new ArrowDictionaryEncoding([Items]);
        var slice = source.Slice(1, WindowLength);
        await Assert.That(await ExportDictionaryAsync(slice, encoding, destination, file)).IsEqualTo((long)WindowLength);
        destination.Position = 0;
        var result = await ImportAsync(destination, file).SingleAsync();
        await Assert.That(result.Fields[0].DictionaryId).IsNotNull();
        await Assert.That(result.Length).IsEqualTo(WindowLength);
        for (var row = 0; row < result.Length; row++)
        {
            await Assert.That(ArrowIpc.SameRun(result.GetValue(row, 0), slice.GetValue(row, 0))).IsTrue();
        }
    }

    /// <summary>Rejects lease export for a nested managed window.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsNestedLeaseExport()
    {
        var source = await CreateBatchAsync();
        await Assert.That(async () =>
        {
            var output = ArrowIpc.ExportBatchesAsync(source.Slice(1, WindowLength), 1, int.MaxValue, MemoryPool<byte>.Shared, CancellationToken.None);
            await using var enumerator = output.GetAsyncEnumerator();
            _ = await enumerator.MoveNextAsync();
        }).Throws<NotSupportedException>();
    }

    /// <summary>Creates nested source storage through the public IPC writer and importer.</summary>
    /// <returns>Decoded source batch.</returns>
    private static async Task<ArrowManagedBatch> CreateBatchAsync()
    {
        IReadOnlyDictionary<string, ArrowNestedType> fields = new Dictionary<string, ArrowNestedType>
        {
            [Data] = ArrowNestedType.Scalar(typeof(byte[])),
            [Values] = ArrowNestedType.LargeList(ArrowNestedType.Scalar(typeof(int))),
        };
        IReadOnlyDictionary<string, ArrowNestedType> schema = new Dictionary<string, ArrowNestedType>
        {
            [Items] = ArrowNestedType.List(ArrowNestedType.Struct(fields)),
            [Pair] = ArrowNestedType.FixedSizeList(ArrowNestedType.Scalar(typeof(int)), PairSize),
        };
        IReadOnlyDictionary<string, object?>[] rows =
        [
            new Dictionary<string, object?> { [Items] = Array.Empty<object?>(), [Pair] = new object?[] { PrefixNumber, PrefixNumber } },
            new Dictionary<string, object?> { [Items] = null, [Pair] = null },
            new Dictionary<string, object?> { [Items] = Array.Empty<object?>(), [Pair] = new object?[] { 1, null } },
            new Dictionary<string, object?>
            {
                [Items] = new object?[] { new Dictionary<string, object?> { [Data] = new byte[] { OriginalByte, 0 }, [Values] = new object?[] { OriginalNumber, null } }, null },
                [Pair] = new object?[] { null, OriginalNumber },
            },
            new Dictionary<string, object?> { [Items] = null, [Pair] = new object?[] { SuffixNumber, SuffixNumber } },
        ];
        await using var stream = new MemoryStream();
        _ = await ArrowIpc.WriteNestedStreamAsync(rows.ToAsyncEnumerable(), schema, stream, CancellationToken.None);
        stream.Position = 0;
        return await ArrowIpc.ReadBatchesAsync(stream, CancellationToken.None).SingleAsync();
    }

    /// <summary>Exports the managed window with the selected IPC framing.</summary>
    /// <param name="batch">Source window.</param>
    /// <param name="destination">Output stream.</param>
    /// <param name="file">Whether to use file framing.</param>
    /// <returns>The written row count.</returns>
    private static ValueTask<long> ExportAsync(ArrowManagedBatch batch, Stream destination, bool file) =>
        file ? ArrowIpc.WriteFileAsync(batch, destination, CancellationToken.None) : ArrowIpc.WriteStreamAsync(batch, destination, CancellationToken.None);

    /// <summary>Exports a managed window with dictionary encoding.</summary>
    /// <param name="batch">Source window.</param>
    /// <param name="encoding">Selected fields.</param>
    /// <param name="destination">Output stream.</param>
    /// <param name="file">Whether to use file framing.</param>
    /// <returns>The written row count.</returns>
    private static ValueTask<long> ExportDictionaryAsync(ArrowManagedBatch batch, ArrowDictionaryEncoding encoding, Stream destination, bool file) =>
        file ? ArrowIpc.WriteDictionaryFileAsync(batch, encoding, destination, CancellationToken.None) : ArrowIpc.WriteDictionaryStreamAsync(batch, encoding, destination, CancellationToken.None);

    /// <summary>Imports managed batches with the selected IPC framing.</summary>
    /// <param name="source">Input stream.</param>
    /// <param name="file">Whether to use file framing.</param>
    /// <returns>Decoded batches.</returns>
    private static IAsyncEnumerable<ArrowManagedBatch> ImportAsync(Stream source, bool file) =>
        file ? ArrowIpc.ReadFileBatchesAsync(source, CancellationToken.None) : ArrowIpc.ReadBatchesAsync(source, CancellationToken.None);
}
