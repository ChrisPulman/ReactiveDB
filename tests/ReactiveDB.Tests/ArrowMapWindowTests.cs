// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies managed map windows and recursive ownership.</summary>
public sealed class ArrowMapWindowTests
{
    /// <summary>Map column name.</summary>
    private const string Entries = "entries";

    /// <summary>Binary field in a map value.</summary>
    private const string Data = "data";

    /// <summary>List field in a map value.</summary>
    private const string Items = "items";

    /// <summary>Number of rows in the selected window.</summary>
    private const int WindowLength = 3;

    /// <summary>Index of the populated row in the selected window.</summary>
    private const int PopulatedWindowRow = 2;

    /// <summary>Index of the populated row in the source batch.</summary>
    private const int PopulatedSourceRow = 3;

    /// <summary>Number of entries in the populated map.</summary>
    private const int EntryCount = 2;

    /// <summary>Original binary key byte.</summary>
    private const byte KeyByte = 41;

    /// <summary>Original binary value byte.</summary>
    private const byte DataByte = 42;

    /// <summary>Original nested binary list byte.</summary>
    private const byte ItemByte = 43;

    /// <summary>Key before the selected window.</summary>
    private static readonly byte[] PrefixKey = [1];

    /// <summary>Key after the selected window.</summary>
    private static readonly byte[] SuffixKey = [EntryCount];

    /// <summary>First key in the selected map.</summary>
    private static readonly byte[] FirstKey = [KeyByte, 0];

    /// <summary>Second key in the selected map.</summary>
    private static readonly byte[] SecondKey = [KeyByte + 1];

    /// <summary>Binary field in the selected map.</summary>
    private static readonly byte[] DataValue = [DataByte, 0];

    /// <summary>Nested binary item in the selected map.</summary>
    private static readonly byte[] ItemValue = [ItemByte, 0];

    /// <summary>Round trips null, empty and populated maps in a nonzero window.</summary>
    /// <param name="file">Whether to use file framing.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task RoundTripsMapSlice(bool file)
    {
        var source = await CreateBatchAsync();
        var window = source.Slice(1, WindowLength);
        await using var destination = new MemoryStream();
        await Assert.That(await ExportAsync(window, destination, file)).IsEqualTo((long)WindowLength);
        destination.Position = 0;
        var result = await ImportAsync(destination, file).SingleAsync();
        await Assert.That(result.Length).IsEqualTo(WindowLength);
        await Assert.That(result.GetName(0)).IsEqualTo(Entries);
        await Assert.That(result.GetValue(0, 0)).IsNull();
        await Assert.That((KeyValuePair<object, object?>[])result.GetValue(1, 0)!).IsEmpty();
        var map = (KeyValuePair<object, object?>[])result.GetValue(PopulatedWindowRow, 0)!;
        await Assert.That(map.Length).IsEqualTo(EntryCount);
        await Assert.That(((byte[])map[0].Key).SequenceEqual(FirstKey)).IsTrue();
        var value = (Dictionary<string, object?>)map[0].Value!;
        await Assert.That(((byte[])value[Data]!).SequenceEqual(DataValue)).IsTrue();
        var items = (object?[])value[Items]!;
        await Assert.That(items.Length).IsEqualTo(EntryCount);
        await Assert.That(((byte[])items[0]!).SequenceEqual(ItemValue)).IsTrue();
        await Assert.That(items[1]).IsNull();
        await Assert.That(((byte[])map[1].Key).SequenceEqual(SecondKey)).IsTrue();
        await Assert.That(map[1].Value).IsNull();
    }

    /// <summary>Returned map entries, keys and recursively nested values do not alias retained storage.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MapValuesAreOwnedCopiesAcrossSlices()
    {
        var source = await CreateBatchAsync();
        var window = source.Slice(1, WindowLength).Slice(PopulatedWindowRow, 1);
        var map = (KeyValuePair<object, object?>[])window.GetValue(0, 0)!;
        var key = (byte[])map[0].Key;
        var value = (Dictionary<string, object?>)map[0].Value!;
        var data = (byte[])value[Data]!;
        var items = (object?[])value[Items]!;
        var item = (byte[])items[0]!;
        key[0] = 0;
        data[0] = 0;
        item[0] = 0;
        items[0] = null;
        value[Data] = null;
        map[0] = default;

        await AssertOriginalValueAsync(source, PopulatedSourceRow);
        await AssertOriginalValueAsync(window, 0);
        await using var destination = new MemoryStream();
        await Assert.That(await ExportAsync(window, destination, false)).IsEqualTo(1L);
        destination.Position = 0;
        var result = await ImportAsync(destination, false).SingleAsync();
        await AssertOriginalValueAsync(result, 0);
    }

    /// <summary>Checks a retained or reimported map after mutation of a previously returned value.</summary>
    /// <param name="batch">Batch to inspect.</param>
    /// <param name="row">Row containing the populated map.</param>
    /// <returns>Assertion completion.</returns>
    private static async Task AssertOriginalValueAsync(ArrowManagedBatch batch, int row)
    {
        var map = (KeyValuePair<object, object?>[])batch.GetValue(row, 0)!;
        await Assert.That(map.Length).IsEqualTo(EntryCount);
        await Assert.That(((byte[])map[0].Key)[0]).IsEqualTo(KeyByte);
        var value = (Dictionary<string, object?>)map[0].Value!;
        await Assert.That(((byte[])value[Data]!)[0]).IsEqualTo(DataByte);
        await Assert.That(((byte[])((object?[])value[Items]!)[0]!)[0]).IsEqualTo(ItemByte);
        await Assert.That(map[1].Value).IsNull();
    }

    /// <summary>Creates map storage through the public nested writer and managed importer.</summary>
    /// <returns>Decoded source batch.</returns>
    private static async Task<ArrowManagedBatch> CreateBatchAsync()
    {
        IReadOnlyDictionary<string, ArrowNestedType> valueFields = new Dictionary<string, ArrowNestedType>
        {
            [Data] = ArrowNestedType.Scalar(typeof(byte[])),
            [Items] = ArrowNestedType.List(ArrowNestedType.Scalar(typeof(byte[]))),
        };
        IReadOnlyDictionary<string, ArrowNestedType> schema = new Dictionary<string, ArrowNestedType>
        {
            [Entries] = ArrowNestedType.Map(ArrowNestedType.Scalar(typeof(byte[])), ArrowNestedType.Struct(valueFields)),
        };
        IReadOnlyDictionary<string, object?>[] rows =
        [
            new Dictionary<string, object?> { [Entries] = new KeyValuePair<object, object?>[] { new(PrefixKey, null) } },
            new Dictionary<string, object?> { [Entries] = null },
            new Dictionary<string, object?> { [Entries] = Array.Empty<KeyValuePair<object, object?>>() },
            new Dictionary<string, object?>
            {
                [Entries] = new KeyValuePair<object, object?>[]
                {
                    new(FirstKey, new Dictionary<string, object?> { [Data] = DataValue, [Items] = new object?[] { ItemValue, null } }),
                    new(SecondKey, null),
                },
            },
            new Dictionary<string, object?> { [Entries] = new KeyValuePair<object, object?>[] { new(SuffixKey, null) } },
        ];
        await using var stream = new MemoryStream();
        _ = await ArrowIpc.WriteNestedStreamAsync(rows.ToAsyncEnumerable(), schema, stream, CancellationToken.None);
        stream.Position = 0;
        return await ArrowIpc.ReadBatchesAsync(stream, CancellationToken.None).SingleAsync();
    }

    /// <summary>Exports a managed window with the selected framing.</summary>
    /// <param name="batch">Source window.</param>
    /// <param name="destination">Output stream.</param>
    /// <param name="file">Whether to use file framing.</param>
    /// <returns>The written row count.</returns>
    private static ValueTask<long> ExportAsync(ArrowManagedBatch batch, Stream destination, bool file) =>
        file ? ArrowIpc.WriteFileAsync(batch, destination, CancellationToken.None) : ArrowIpc.WriteStreamAsync(batch, destination, CancellationToken.None);

    /// <summary>Imports batches with the selected framing.</summary>
    /// <param name="source">Input stream.</param>
    /// <param name="file">Whether to use file framing.</param>
    /// <returns>Decoded batches.</returns>
    private static IAsyncEnumerable<ArrowManagedBatch> ImportAsync(Stream source, bool file) =>
        file ? ArrowIpc.ReadFileBatchesAsync(source, CancellationToken.None) : ArrowIpc.ReadBatchesAsync(source, CancellationToken.None);
}
