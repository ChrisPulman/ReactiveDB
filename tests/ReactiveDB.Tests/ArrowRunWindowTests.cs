// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies run-end encoded managed windows and binary ownership.</summary>
public sealed class ArrowRunWindowTests
{
    /// <summary>Run-end encoded binary column.</summary>
    private const string Data = "data";

    /// <summary>Number of rows selected across run boundaries.</summary>
    private const int WindowLength = 5;

    /// <summary>Start of the outer window in the source.</summary>
    private const int OuterStart = 2;

    /// <summary>Length of the outer window.</summary>
    private const int OuterLength = 7;

    /// <summary>Start of the selected window within the outer window.</summary>
    private const int InnerStart = 1;

    /// <summary>Source index inside the first repeated run.</summary>
    private const int FirstRunRow = 3;

    /// <summary>First null row in the selected window.</summary>
    private const int FirstNullRow = 2;

    /// <summary>Second null row in the selected window.</summary>
    private const int SecondNullRow = 3;

    /// <summary>Final row in the selected window.</summary>
    private const int LastWindowRow = 4;

    /// <summary>Original byte of the repeated value.</summary>
    private const byte FirstByte = 42;

    /// <summary>Original byte of the later run.</summary>
    private const byte SecondByte = 77;

    /// <summary>Value after the selected window.</summary>
    private const byte SuffixByte = 2;

    /// <summary>The first repeated binary value.</summary>
    private static readonly byte[] FirstValue = [FirstByte, 0];

    /// <summary>The later repeated binary value.</summary>
    private static readonly byte[] SecondValue = [SecondByte, 0];

    /// <summary>Re-exports a window starting and ending inside runs, preserving values and independent copies.</summary>
    /// <param name="file">Whether to use file framing.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task RoundTripsSliceAcrossRunsWithIndependentBinaryValues(bool file)
    {
        var source = await CreateBatchAsync();
        var window = source.Slice(OuterStart, OuterLength).Slice(InnerStart, WindowLength);
        var first = (byte[])window.GetValue(0, 0)!;
        var duplicate = (byte[])window.GetValue(1, 0)!;
        await Assert.That(ReferenceEquals(first, duplicate)).IsFalse();
        first[0] = 0;
        await Assert.That(duplicate.SequenceEqual(FirstValue)).IsTrue();
        await Assert.That(((byte[])source.GetValue(FirstRunRow, 0)!).SequenceEqual(FirstValue)).IsTrue();
        await Assert.That(((byte[])window.GetValue(0, 0)!).SequenceEqual(FirstValue)).IsTrue();

        await using var destination = new MemoryStream();
        await Assert.That(await ExportAsync(window, destination, file)).IsEqualTo((long)WindowLength);
        destination.Position = 0;
        var result = await ImportAsync(destination, file).SingleAsync();
        await Assert.That(result.Length).IsEqualTo(WindowLength);
        await Assert.That(result.GetName(0)).IsEqualTo(Data);
        await Assert.That(((byte[])result.GetValue(0, 0)!).SequenceEqual(FirstValue)).IsTrue();
        await Assert.That(((byte[])result.GetValue(1, 0)!).SequenceEqual(FirstValue)).IsTrue();
        await Assert.That(result.GetValue(FirstNullRow, 0)).IsNull();
        await Assert.That(result.GetValue(SecondNullRow, 0)).IsNull();
        await Assert.That(((byte[])result.GetValue(LastWindowRow, 0)!).SequenceEqual(SecondValue)).IsTrue();

        destination.Position = 0;
        var rows = await ReadRowsAsync(destination, file).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(WindowLength);
        var firstRowValue = (byte[])rows[0][Data]!;
        var secondRowValue = (byte[])rows[1][Data]!;
        await Assert.That(firstRowValue.SequenceEqual(FirstValue)).IsTrue();
        await Assert.That(ReferenceEquals(firstRowValue, secondRowValue)).IsFalse();
        firstRowValue[0] = 0;
        await Assert.That(secondRowValue.SequenceEqual(FirstValue)).IsTrue();
        await Assert.That(((byte[])result.GetValue(0, 0)!).SequenceEqual(FirstValue)).IsTrue();
        await Assert.That(rows[FirstNullRow][Data]).IsNull();
        await Assert.That(rows[SecondNullRow][Data]).IsNull();
        await Assert.That(((byte[])rows[LastWindowRow][Data]!).SequenceEqual(SecondValue)).IsTrue();
    }

    /// <summary>Retains the schema when an empty slice is taken at the beginning, inside a run, or at the end.</summary>
    /// <param name="file">Whether to use file framing.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task RoundTripsEmptySlices(bool file)
    {
        var source = await CreateBatchAsync();
        int[] offsets = [0, FirstRunRow, source.Length];
        foreach (var offset in offsets)
        {
            await using var destination = new MemoryStream();
            await Assert.That(await ExportAsync(source.Slice(offset, 0), destination, file)).IsEqualTo(0L);
            destination.Position = 0;
            var result = await ImportAsync(destination, file).SingleAsync();
            await Assert.That(result.Length).IsEqualTo(0);
            await Assert.That(result.ColumnCount).IsEqualTo(1);
            await Assert.That(result.GetName(0)).IsEqualTo(Data);
        }
    }

    /// <summary>Creates a source batch with repeated, null, and distinct binary runs.</summary>
    /// <returns>The imported managed batch.</returns>
    private static async Task<ArrowManagedBatch> CreateBatchAsync()
    {
        IReadOnlyDictionary<string, ArrowNestedType> schema = new Dictionary<string, ArrowNestedType> { [Data] = ArrowNestedType.RunEndEncoded(ArrowNestedType.Scalar(typeof(byte[]))) };
        IReadOnlyDictionary<string, object?>[] rows =
        [
            Row([1]),
            Row([1]),
            Row(FirstValue),
            Row(FirstValue),
            Row(FirstValue),
            Row(null),
            Row(null),
            Row(SecondValue),
            Row(SecondValue),
            Row([SuffixByte]),
        ];
        await using var stream = new MemoryStream();
        _ = await ArrowIpc.WriteNestedStreamAsync(rows.ToAsyncEnumerable(), schema, stream, CancellationToken.None);
        stream.Position = 0;
        return await ArrowIpc.ReadBatchesAsync(stream, CancellationToken.None).SingleAsync();
    }

    /// <summary>Creates a row containing one binary value.</summary>
    /// <param name="value">Binary value or null.</param>
    /// <returns>The row.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static Dictionary<string, object?> Row(byte[]? value) => new() { [Data] = value };

    /// <summary>Exports a managed window using the selected IPC framing.</summary>
    /// <param name="batch">Source window.</param>
    /// <param name="destination">Output stream.</param>
    /// <param name="file">Whether to use file framing.</param>
    /// <returns>The written row count.</returns>
    private static ValueTask<long> ExportAsync(ArrowManagedBatch batch, Stream destination, bool file) =>
        file ? ArrowIpc.WriteFileAsync(batch, destination, CancellationToken.None) : ArrowIpc.WriteStreamAsync(batch, destination, CancellationToken.None);

    /// <summary>Imports managed batches using the selected IPC framing.</summary>
    /// <param name="source">Input stream.</param>
    /// <param name="file">Whether to use file framing.</param>
    /// <returns>Decoded batches.</returns>
    private static IAsyncEnumerable<ArrowManagedBatch> ImportAsync(Stream source, bool file) =>
        file ? ArrowIpc.ReadFileBatchesAsync(source, CancellationToken.None) : ArrowIpc.ReadBatchesAsync(source, CancellationToken.None);

    /// <summary>Reads public rows using the selected IPC framing.</summary>
    /// <param name="source">Input stream.</param>
    /// <param name="file">Whether to use file framing.</param>
    /// <returns>Decoded rows.</returns>
    private static IAsyncEnumerable<IReadOnlyDictionary<string, object?>> ReadRowsAsync(Stream source, bool file) =>
        file ? ArrowIpc.ReadFileAsync(source, CancellationToken.None) : ArrowIpc.ReadStreamAsync(source, CancellationToken.None);
}
