// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks sparse and dense union values across IPC framing and compression.</summary>
public sealed class ArrowUnionTests
{
    /// <summary>Union column name.</summary>
    private const string Column = "choice";

    /// <summary>Name of the integer alternative.</summary>
    private const string NumberName = "number";

    /// <summary>Integer alternative payload.</summary>
    private const int Number = 7;

    /// <summary>Index of the tagged-null row.</summary>
    private const int TaggedNullRow = 2;

    /// <summary>Index of the bare-null row.</summary>
    private const int BareNullRow = 3;

    /// <summary>Number of permitted union alternatives.</summary>
    private const int MaximumAlternatives = 128;

    /// <summary>Separate dictionary identifier for the run column's integer alternative.</summary>
    private const long RunDictionaryId = 2;

    /// <summary>Expected list binary payload.</summary>
    private static readonly byte[] ExpectedBytes = [0, 1];

    /// <summary>Binary payload used inside dictionary values.</summary>
    private static readonly byte[] DictionaryBytes = [1, 0];

    /// <summary>Round trips tagged scalar and nested null alternatives.</summary>
    /// <param name="dense">Whether to write dense child offsets.</param>
    /// <param name="file">Whether to use file framing.</param>
    /// <param name="compression">Buffer compression.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(false, false, ArrowIpcCompression.None)]
    [Arguments(true, false, ArrowIpcCompression.None)]
    [Arguments(false, true, ArrowIpcCompression.Lz4)]
    [Arguments(true, true, ArrowIpcCompression.Zstandard)]
    public async Task RoundTripsAlternatives(bool dense, bool file, ArrowIpcCompression compression)
    {
        var alternatives = new Dictionary<string, ArrowNestedType> { [NumberName] = ArrowNestedType.Scalar(typeof(int)), ["items"] = ArrowNestedType.List(ArrowNestedType.BinaryView()) };
        var union = dense ? ArrowNestedType.DenseUnion(alternatives) : ArrowNestedType.SparseUnion(alternatives);
        var schema = new Dictionary<string, ArrowNestedType> { [Column] = union };
        IReadOnlyDictionary<string, object?>[] rows =
        [
            new Dictionary<string, object?> { [Column] = new ArrowUnionValue(0, Number) },
            new Dictionary<string, object?> { [Column] = new ArrowUnionValue(1, new object?[] { new byte[] { 0, 1 }, null }) },
            new Dictionary<string, object?> { [Column] = new ArrowUnionValue(1, null) },
            new Dictionary<string, object?> { [Column] = null },
        ];
        await using var output = new MemoryStream();
        var count = file
            ? await ArrowIpc.WriteNestedFileAsync(rows.ToAsyncEnumerable(), schema, compression, output, CancellationToken.None)
            : await ArrowIpc.WriteNestedStreamAsync(rows.ToAsyncEnumerable(), schema, compression, output, CancellationToken.None);
        await Assert.That(count).IsEqualTo((long)rows.Length);
        output.Position = 0;
        var actual = await (file ? ArrowIpc.ReadFileAsync(output, CancellationToken.None) : ArrowIpc.ReadStreamAsync(output, CancellationToken.None)).ToArrayAsync();
        await Assert.That(actual.Length).IsEqualTo(rows.Length);
        await Assert.That((ArrowUnionValue)actual[0][Column]!).IsEqualTo(new(0, Number));
        var list = (ArrowUnionValue)actual[1][Column]!;
        await Assert.That(list.TypeId).IsEqualTo(1);
        var items = (object?[])list.Value!;
        await Assert.That(((byte[])items[0]!).SequenceEqual(ExpectedBytes)).IsTrue();
        await Assert.That(items[1]).IsNull();
        await Assert.That((ArrowUnionValue)actual[TaggedNullRow][Column]!).IsEqualTo(new(1, null));
        await Assert.That((ArrowUnionValue)actual[BareNullRow][Column]!).IsEqualTo(new(0, null));
    }

    /// <summary>Rejects unsupported factory inputs and invalid selected alternatives.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task RejectsInvalidInputs()
    {
        await Assert.That(static () => ArrowNestedType.SparseUnion(null!)).Throws<ArgumentNullException>();
        await Assert.That(static () => ArrowNestedType.DenseUnion(new Dictionary<string, ArrowNestedType>())).Throws<ArgumentException>();
        var excessive = new Dictionary<string, ArrowNestedType>();
        for (var index = 0; index <= MaximumAlternatives; index++)
        {
            excessive.Add($"value{index}", ArrowNestedType.Scalar(typeof(int)));
        }

        await Assert.That(() => ArrowNestedType.SparseUnion(excessive)).Throws<ArgumentException>();
        var alternatives = new Dictionary<string, ArrowNestedType> { [NumberName] = ArrowNestedType.Scalar(typeof(int)) };
        var schema = new Dictionary<string, ArrowNestedType> { [Column] = ArrowNestedType.DenseUnion(alternatives) };
        foreach (var value in new object[] { 1, new ArrowUnionValue(-1, null), new ArrowUnionValue(1, null), new ArrowUnionValue(0, "wrong") })
        {
            IReadOnlyDictionary<string, object?>[] rows = [new Dictionary<string, object?> { [Column] = value }];
            await using var output = new MemoryStream();
            await Assert.That(async () => await ArrowIpc.WriteNestedStreamAsync(rows.ToAsyncEnumerable(), schema, output, CancellationToken.None)).Throws<ArgumentException>();
        }
    }

    /// <summary>Preserves dictionary and run nesting and copies mutable union payloads.</summary>
    /// <param name="dense">Whether to use dense layout.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task RoundTripsDictionaryAndRuns(bool dense)
    {
        var alternatives = new Dictionary<string, ArrowNestedType> { [NumberName] = ArrowNestedType.Dictionary(ArrowNestedType.Scalar(typeof(int)), 0), ["bytes"] = ArrowNestedType.BinaryView() };
        var union = dense ? ArrowNestedType.DenseUnion(alternatives) : ArrowNestedType.SparseUnion(alternatives);
        var runAlternatives = new Dictionary<string, ArrowNestedType>(alternatives) { [NumberName] = ArrowNestedType.Dictionary(ArrowNestedType.Scalar(typeof(int)), RunDictionaryId) };
        var runUnion = dense ? ArrowNestedType.DenseUnion(runAlternatives) : ArrowNestedType.SparseUnion(runAlternatives);
        var schema = new Dictionary<string, ArrowNestedType> { [Column] = ArrowNestedType.Dictionary(union, 1), ["runs"] = ArrowNestedType.RunEndEncoded(runUnion) };
        var rows = new List<IReadOnlyDictionary<string, object?>>();
        foreach (var value in new object?[] { new ArrowUnionValue(0, Number), new ArrowUnionValue(0, Number), new ArrowUnionValue(1, DictionaryBytes), new ArrowUnionValue(1, null), null })
        {
            rows.Add(new Dictionary<string, object?> { [Column] = value, ["runs"] = value });
        }

        await using var output = new MemoryStream();
        await Assert.That(await ArrowIpc.WriteNestedStreamAsync(rows.ToAsyncEnumerable(), schema, output, CancellationToken.None)).IsEqualTo((long)rows.Count);
        output.Position = 0;
        var batch = await ArrowIpc.ReadBatchesAsync(output, CancellationToken.None).SingleAsync();
        await Assert.That(batch.GetValue(0, 0)).IsEqualTo(new ArrowUnionValue(0, Number));
        await Assert.That(batch.GetValue(1, 1)).IsEqualTo(new ArrowUnionValue(0, Number));
        var selected = (ArrowUnionValue)batch.GetValue(TaggedNullRow, 0)!;
        ((byte[])selected.Value!)[0] = 0;
        var fresh = (ArrowUnionValue)batch.GetValue(TaggedNullRow, 0)!;
        await Assert.That(((byte[])fresh.Value!)[0]).IsEqualTo((byte)1);
        await using var exported = new MemoryStream();
        await Assert.That(await ArrowIpc.WriteFileAsync(batch.Slice(1, TaggedNullRow), exported, CancellationToken.None)).IsEqualTo((long)TaggedNullRow);
        exported.Position = 0;
        var reread = await ArrowIpc.ReadFileBatchesAsync(exported, CancellationToken.None).SingleAsync();
        await Assert.That(reread.Length).IsEqualTo(TaggedNullRow);
        await Assert.That(reread.GetValue(0, 0)).IsEqualTo(new ArrowUnionValue(0, Number));
        await using var emptyOutput = new MemoryStream();
        await Assert.That(await ArrowIpc.WriteStreamAsync(batch.Slice(batch.Length, 0), emptyOutput, CancellationToken.None)).IsEqualTo(0L);
        emptyOutput.Position = 0;
        var emptyBatch = await ArrowIpc.ReadBatchesAsync(emptyOutput, CancellationToken.None).SingleAsync();
        await Assert.That(emptyBatch.Length).IsEqualTo(0);
    }
}
