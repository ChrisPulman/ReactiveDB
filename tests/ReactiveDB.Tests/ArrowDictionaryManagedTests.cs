// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies dictionary IPC export from managed batch windows.</summary>
public sealed class ArrowDictionaryManagedTests
{
    /// <summary>Dictionary-encoded column name.</summary>
    private const string Name = "name";

    /// <summary>Unencoded column name.</summary>
    private const string Number = "number";

    /// <summary>Repeated dictionary value.</summary>
    private const string RepeatedValue = "alpha";

    /// <summary>Value after the selected window.</summary>
    private const string SuffixValue = "suffix";

    /// <summary>First row retained in the source window.</summary>
    private const int SliceStart = 1;

    /// <summary>Number of rows retained in the source window.</summary>
    private const int SliceLength = 3;

    /// <summary>Index of the final row in the selected window.</summary>
    private const int LastRow = 2;

    /// <summary>Final source row index.</summary>
    private const int SourceLastRow = 4;

    /// <summary>Round trips repeated and null dictionary values in a nonzero slice.</summary>
    /// <param name="file">Whether to use file framing.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task RoundTripsSliceWithoutChangingInput(bool file)
    {
        var source = await CreateBatchAsync();
        var slice = source.Slice(SliceStart, SliceLength);
        await using var destination = new MemoryStream();
        var encoding = new ArrowDictionaryEncoding([Name]);
        var written = await ExportAsync(slice, encoding, destination, file);
        await Assert.That(written).IsEqualTo((long)SliceLength);
        await Assert.That(destination.CanWrite).IsTrue();
        await Assert.That(source.Length).IsEqualTo(SourceLastRow + 1);
        await Assert.That(source.GetValue(0, 0)).IsEqualTo("prefix");
        await Assert.That(source.GetValue(SliceStart, 0)).IsEqualTo(RepeatedValue);
        await Assert.That(source.GetValue(LastRow, 0)).IsNull();
        await Assert.That(source.GetValue(SourceLastRow, 0)).IsEqualTo(SuffixValue);
        await Assert.That(source.Fields[0].DictionaryId).IsNull();
        await Assert.That(slice.GetValue(LastRow, 0)).IsEqualTo(RepeatedValue);
        destination.Position = 0;
        var result = await ImportAsync(destination, file).SingleAsync();
        await Assert.That(result.Length).IsEqualTo(SliceLength);
        await Assert.That(result.GetName(0)).IsEqualTo(Name);
        await Assert.That(result.GetName(1)).IsEqualTo(Number);
        await Assert.That(result.Fields[0].DictionaryId).IsNotNull();
        await Assert.That(result.Fields[1].DictionaryId).IsNull();
        await Assert.That(result.GetValue(0, 0)).IsEqualTo(RepeatedValue);
        await Assert.That(result.GetValue(1, 0)).IsNull();
        await Assert.That(result.GetValue(LastRow, 0)).IsEqualTo(RepeatedValue);
        await Assert.That(result.GetValue(0, 1)).IsEqualTo(1);
        await Assert.That(result.GetValue(1, 1)).IsNull();
        await Assert.That(result.GetValue(LastRow, 1)).IsEqualTo(SliceLength);
        await Assert.That(destination.CanWrite).IsTrue();
    }

    /// <summary>Preserves the schema and ownership for an empty window.</summary>
    /// <param name="file">Whether to use file framing.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task RoundTripsEmptySlice(bool file)
    {
        var source = await CreateBatchAsync();
        await using var destination = new MemoryStream();
        var encoding = new ArrowDictionaryEncoding([Name]);
        var written = await ExportAsync(source.Slice(source.Length, 0), encoding, destination, file);
        await Assert.That(written).IsEqualTo(0L);
        await Assert.That(destination.CanWrite).IsTrue();
        await Assert.That(source.GetValue(SourceLastRow, 0)).IsEqualTo(SuffixValue);
        destination.Position = 0;
        var result = await ImportAsync(destination, file).SingleAsync();
        await Assert.That(result.Length).IsEqualTo(0);
        await Assert.That(result.ColumnCount).IsEqualTo(source.ColumnCount);
        await Assert.That(result.GetName(0)).IsEqualTo(Name);
        await Assert.That(result.GetName(1)).IsEqualTo(Number);
        await Assert.That(result.Fields[0].DictionaryId).IsNotNull();
        await Assert.That(result.Fields[1].DictionaryId).IsNull();
        await Assert.That(destination.CanWrite).IsTrue();
    }

    /// <summary>Creates a plain IPC fixture before importing the managed source.</summary>
    /// <returns>The decoded source batch.</returns>
    private static async Task<ArrowManagedBatch> CreateBatchAsync()
    {
        IReadOnlyDictionary<string, Type> schema = new Dictionary<string, Type> { [Name] = typeof(string), [Number] = typeof(int) };
        IReadOnlyDictionary<string, object?>[] rows =
        [
            new Dictionary<string, object?> { [Name] = "prefix", [Number] = 0 },
            new Dictionary<string, object?> { [Name] = RepeatedValue, [Number] = 1 },
            new Dictionary<string, object?> { [Name] = null, [Number] = null },
            new Dictionary<string, object?> { [Name] = RepeatedValue, [Number] = SliceLength },
            new Dictionary<string, object?> { [Name] = SuffixValue, [Number] = SourceLastRow },
        ];
        await using var stream = new MemoryStream();
        _ = await ArrowIpc.WriteStreamAsync(rows.ToAsyncEnumerable(), schema, stream, CancellationToken.None);
        stream.Position = 0;
        return await ArrowIpc.ReadBatchesAsync(stream, CancellationToken.None).SingleAsync();
    }

    /// <summary>Exports a managed window using the requested IPC framing.</summary>
    /// <param name="batch">Source window.</param>
    /// <param name="encoding">Selected dictionary columns.</param>
    /// <param name="destination">Destination stream.</param>
    /// <param name="file">Whether to use file framing.</param>
    /// <returns>The written row count.</returns>
    private static ValueTask<long> ExportAsync(ArrowManagedBatch batch, ArrowDictionaryEncoding encoding, Stream destination, bool file) =>
        file ? ArrowIpc.WriteDictionaryFileAsync(batch, encoding, destination, CancellationToken.None) : ArrowIpc.WriteDictionaryStreamAsync(batch, encoding, destination, CancellationToken.None);

    /// <summary>Imports managed batches using the requested IPC framing.</summary>
    /// <param name="source">Input stream.</param>
    /// <param name="file">Whether to use file framing.</param>
    /// <returns>The decoded batches.</returns>
    private static IAsyncEnumerable<ArrowManagedBatch> ImportAsync(Stream source, bool file) =>
        file ? ArrowIpc.ReadFileBatchesAsync(source, CancellationToken.None) : ArrowIpc.ReadBatchesAsync(source, CancellationToken.None);
}
