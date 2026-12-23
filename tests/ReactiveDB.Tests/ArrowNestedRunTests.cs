// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks run-end encoding combined with recursive nested values.</summary>
public sealed class ArrowNestedRunTests
{
    /// <summary>Run-end encoded struct column.</summary>
    private const string Record = "record";

    /// <summary>Map field in the struct.</summary>
    private const string Entries = "entries";

    /// <summary>List field in the struct.</summary>
    private const string Items = "items";

    /// <summary>List of run-end encoded text values.</summary>
    private const string Texts = "texts";

    /// <summary>Key of the populated map entry.</summary>
    private const string Key = "key";

    /// <summary>String stored outside the inline view buffer.</summary>
    private const string LongText = "a long value containing 東京";

    /// <summary>Number of rows in each fixture.</summary>
    private const int RowCount = 3;

    /// <summary>Number of entries in the populated map and list.</summary>
    private const int ItemCount = 2;

    /// <summary>Values in the populated map entry.</summary>
    private static readonly object?[] MapValues = [LongText, null];

    /// <summary>Expected decoded values in the encoded list.</summary>
    private static readonly object?[] TextValues = [LongText, LongText, null, null, "short"];

    /// <summary>Round trips a run of structs containing maps and nullable lists.</summary>
    /// <param name="file">Whether to use file framing.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task RoundTripsRunOfNestedStructs(bool file)
    {
        var fields = new Dictionary<string, ArrowNestedType>
        {
            [Entries] = ArrowNestedType.Map(ArrowNestedType.Utf8View(), ArrowNestedType.List(ArrowNestedType.Utf8View())),
            [Items] = ArrowNestedType.List(ArrowNestedType.Utf8View()),
        };
        var schema = new Dictionary<string, ArrowNestedType> { [Record] = ArrowNestedType.RunEndEncoded(ArrowNestedType.Struct(fields)) };
        var shared = new Dictionary<string, object?> { [Entries] = new KeyValuePair<object, object?>[] { new(Key, MapValues), new("null", null) }, [Items] = new object?[] { null, LongText } };
        IReadOnlyDictionary<string, object?>[] rows =
        [
            new Dictionary<string, object?> { [Record] = shared },
            new Dictionary<string, object?> { [Record] = shared },
            new Dictionary<string, object?> { [Record] = null },
        ];

        var actual = await RoundTripAsync(rows, schema, file);
        await Assert.That(actual.Length).IsEqualTo(RowCount);
        await Assert.That(actual[2][Record]).IsNull();
        var first = (Dictionary<string, object?>)actual[0][Record]!;
        var second = (Dictionary<string, object?>)actual[1][Record]!;
        var firstEntries = (KeyValuePair<object, object?>[])first[Entries]!;
        var secondEntries = (KeyValuePair<object, object?>[])second[Entries]!;
        await Assert.That(firstEntries.Length).IsEqualTo(ItemCount);
        await Assert.That(firstEntries[0].Key).IsEqualTo(Key);
        await Assert.That(firstEntries[1].Value).IsNull();
        var firstList = (object?[])firstEntries[0].Value!;
        var secondList = (object?[])secondEntries[0].Value!;
        await Assert.That(firstList.Length).IsEqualTo(ItemCount);
        await Assert.That(firstList[0]).IsEqualTo(LongText);
        await Assert.That(firstList[1]).IsNull();
        var firstItems = (object?[])first[Items]!;
        var secondItems = (object?[])second[Items]!;
        await Assert.That(firstItems[0]).IsNull();
        await Assert.That(firstItems[1]).IsEqualTo(LongText);

        firstList[0] = "changed";
        firstItems[1] = "changed";
        first[Entries] = null;
        await Assert.That(secondList[0]).IsEqualTo(LongText);
        await Assert.That(secondItems[1]).IsEqualTo(LongText);
        await Assert.That(second[Entries]).IsNotNull();
    }

    /// <summary>Round trips run-end encoded nullable view values inside lists.</summary>
    /// <param name="file">Whether to use file framing.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task RoundTripsListOfEncodedViews(bool file)
    {
        var schema = new Dictionary<string, ArrowNestedType> { [Texts] = ArrowNestedType.List(ArrowNestedType.RunEndEncoded(ArrowNestedType.Utf8View())) };
        IReadOnlyDictionary<string, object?>[] rows =
        [
            new Dictionary<string, object?> { [Texts] = new object?[] { LongText, LongText, null, null, "short" } },
            new Dictionary<string, object?> { [Texts] = Array.Empty<object?>() },
            new Dictionary<string, object?> { [Texts] = null },
        ];

        var actual = await RoundTripAsync(rows, schema, file);
        await Assert.That(actual.Length).IsEqualTo(RowCount);
        var texts = (object?[])actual[0][Texts]!;
        await Assert.That(texts.SequenceEqual(TextValues)).IsTrue();
        await Assert.That((object?[])actual[1][Texts]!).IsEmpty();
        await Assert.That(actual[2][Texts]).IsNull();
    }

    /// <summary>Writes and reads rows using the selected IPC framing.</summary>
    /// <param name="rows">Input rows.</param>
    /// <param name="schema">Nested column types.</param>
    /// <param name="file">Whether to use file framing.</param>
    /// <returns>The decoded rows.</returns>
    private static async Task<IReadOnlyDictionary<string, object?>[]> RoundTripAsync(
        IReadOnlyDictionary<string, object?>[] rows,
        IReadOnlyDictionary<string, ArrowNestedType> schema,
        bool file)
    {
        await using var stream = new MemoryStream();
        var count = file
            ? await ArrowIpc.WriteNestedFileAsync(rows.ToAsyncEnumerable(), schema, stream, CancellationToken.None)
            : await ArrowIpc.WriteNestedStreamAsync(rows.ToAsyncEnumerable(), schema, stream, CancellationToken.None);
        await Assert.That(count).IsEqualTo((long)RowCount);
        stream.Position = 0;
        return await (file
            ? ArrowIpc.ReadFileAsync(stream, CancellationToken.None)
            : ArrowIpc.ReadStreamAsync(stream, CancellationToken.None)).ToArrayAsync();
    }
}
