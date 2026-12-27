// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks nested dictionary values and dependencies through IPC output.</summary>
public sealed class ArrowNestedDictionaryWriteTests
{
    /// <summary>Rows per physical writer batch.</summary>
    private const int BatchRows = 4096;

    /// <summary>Nested data column name.</summary>
    private const string Items = "items";

    /// <summary>Repeated nested text payload.</summary>
    private const string TextValue = "value";

    /// <summary>Identifier of the view dictionary.</summary>
    private const long ViewDictionaryId = 11;

    /// <summary>Identifier of the list dictionary.</summary>
    private const long ListDictionaryId = 12;

    /// <summary>Signed byte index width in bits.</summary>
    private const int IndexBits = 8;

    /// <summary>Additional rows following the full batch.</summary>
    private const int TailRows = 2;

    /// <summary>Identifier of the map value dictionary.</summary>
    private const long MapDictionaryId = 2;

    /// <summary>Identifier of the enclosing dictionary.</summary>
    private const long OuterDictionaryId = 3;

    /// <summary>List-view layout variant.</summary>
    private const int ListViewLayout = 2;

    /// <summary>Checks nested dictionary additions across batch boundaries.</summary>
    /// <param name="file">Whether to use IPC file framing.</param>
    /// <param name="compression">The per-buffer codec.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(false, ArrowIpcCompression.None)]
    [Arguments(true, ArrowIpcCompression.None)]
    [Arguments(false, ArrowIpcCompression.Lz4)]
    [Arguments(true, ArrowIpcCompression.Zstandard)]
    public async Task RoundTripsDictionaryOfListsWithDictionaryChildren(bool file, ArrowIpcCompression compression)
    {
        var text = ArrowNestedType.Dictionary(ArrowNestedType.Utf8View(), ViewDictionaryId, IndexBits);
        var lists = ArrowNestedType.Dictionary(ArrowNestedType.List(text), ListDictionaryId, IndexBits);
        var schema = new Dictionary<string, ArrowNestedType> { [Items] = lists };
        var rows = new IReadOnlyDictionary<string, object?>[BatchRows + TailRows];
        for (var index = 0; index < rows.Length; index++)
        {
            var items = index == BatchRows ? null : new object?[] { index > BatchRows ? "later external payload" : "first", null };
            rows[index] = new Dictionary<string, object?> { [Items] = items };
        }

        await using var output = new MemoryStream();
        var count = file
            ? await ArrowIpc.WriteNestedFileAsync(rows.ToAsyncEnumerable(), schema, compression, output, CancellationToken.None)
            : await ArrowIpc.WriteNestedStreamAsync(rows.ToAsyncEnumerable(), schema, compression, output, CancellationToken.None);
        await Assert.That(count).IsEqualTo((long)rows.Length);
        output.Position = 0;
        var actual = file
            ? await ArrowIpc.ReadFileAsync(output, CancellationToken.None).ToArrayAsync()
            : await ArrowIpc.ReadStreamAsync(output, CancellationToken.None).ToArrayAsync();
        await Assert.That(actual.Length).IsEqualTo(rows.Length);
        await Assert.That(((object?[])actual[0][Items]!)[0]).IsEqualTo("first");
        await Assert.That(actual[BatchRows][Items]).IsNull();
        await Assert.That(((object?[])actual[BatchRows + 1][Items]!)[0]).IsEqualTo("later external payload");
        await Assert.That(((object?[])actual[BatchRows + 1][Items]!)[1]).IsNull();
    }

    /// <summary>Checks encoded values in struct, map, list-view and run-end children.</summary>
    /// <param name="kind">The nested layout variant.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(2)]
    [Arguments(3)]
    public async Task RoundTripsDictionaryInNestedLayouts(int kind)
    {
        var leaf = ArrowNestedType.Dictionary(ArrowNestedType.Scalar(typeof(string)), 1);
        var (type, value) = kind switch
        {
            0 => (ArrowNestedType.Struct(new Dictionary<string, ArrowNestedType> { ["text"] = leaf }),
                (object)new Dictionary<string, object?> { ["text"] = TextValue }),
            1 => (ArrowNestedType.Map(leaf, ArrowNestedType.Dictionary(ArrowNestedType.Scalar(typeof(string)), MapDictionaryId)),
                (object)new KeyValuePair<object, object?>[] { new("key", TextValue) }),
            ListViewLayout => (ArrowNestedType.ListView(leaf), (object)new object?[] { TextValue, null }),
            _ => (ArrowNestedType.RunEndEncoded(leaf), (object)TextValue),
        };
        var schema = new Dictionary<string, ArrowNestedType> { [Items] = ArrowNestedType.Dictionary(type, OuterDictionaryId) };
        IReadOnlyDictionary<string, object?>[] rows =
        [
            new Dictionary<string, object?> { [Items] = value },
            new Dictionary<string, object?> { [Items] = value },
        ];
        await using var output = new MemoryStream();
        await ArrowIpc.WriteNestedStreamAsync(rows.ToAsyncEnumerable(), schema, output, CancellationToken.None);
        output.Position = 0;
        var actual = await ArrowIpc.ReadStreamAsync(output, CancellationToken.None).ToArrayAsync();
        await Assert.That(actual.Length).IsEqualTo(rows.Length);
        await Assert.That(ArrowIpc.SameRun(actual[0][Items], value)).IsTrue();
        await Assert.That(ArrowIpc.SameRun(actual[1][Items], value)).IsTrue();
    }

    /// <summary>Rejects duplicate identifiers before publishing any bytes.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task RejectsDuplicateDictionaryIdentifiers()
    {
        var value = ArrowNestedType.Dictionary(ArrowNestedType.Scalar(typeof(string)), 1);
        var schema = new Dictionary<string, ArrowNestedType> { ["left"] = value, ["right"] = value };
        await using var output = new MemoryStream();
        await Assert.That(async () => await ArrowIpc.WriteNestedStreamAsync(
            Array.Empty<IReadOnlyDictionary<string, object?>>().ToAsyncEnumerable(),
            schema,
            output,
            CancellationToken.None)).Throws<ArgumentException>();
        await Assert.That(output.Length).IsEqualTo(0L);
    }

    /// <summary>Bounds dictionary growth by the signed index width.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task RejectsNestedDictionaryIndexOverflow()
    {
        var schema = new Dictionary<string, ArrowNestedType> { [Items] = ArrowNestedType.List(ArrowNestedType.Dictionary(ArrowNestedType.Scalar(typeof(int)), 1, IndexBits)) };
        var items = new object?[sbyte.MaxValue + TailRows];
        for (var index = 0; index < items.Length; index++)
        {
            items[index] = index;
        }

        IReadOnlyDictionary<string, object?>[] rows =
        [
            new Dictionary<string, object?> { [Items] = items },
        ];
        await using var output = new MemoryStream();
        await Assert.That(async () => await ArrowIpc.WriteNestedStreamAsync(rows.ToAsyncEnumerable(), schema, output, CancellationToken.None)).Throws<InvalidDataException>();
    }
}
