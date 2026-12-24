// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Round trips ordered Arrow maps through both IPC formats.</summary>
public sealed class ArrowMapRoundTripTests
{
    /// <summary>Integer-keyed scalar map column.</summary>
    private const string Numbers = "numbers";

    /// <summary>String-keyed map of lists column.</summary>
    private const string Lists = "lists";

    /// <summary>Number of rows in the fixture.</summary>
    private const long RowCount = 3;

    /// <summary>Number of entries in each populated map.</summary>
    private const int EntryCount = 3;

    /// <summary>A repeated integer key.</summary>
    private const int DuplicateKey = 7;

    /// <summary>A distinct integer key.</summary>
    private const int OtherKey = 2;

    /// <summary>Number of elements in the first nested list.</summary>
    private const int ListLength = 3;

    /// <summary>Last element in the first nested list.</summary>
    private const int LastListValue = 9;

    /// <summary>A repeated string key.</summary>
    private const string RepeatedKey = "repeated";

    /// <summary>Values in the first nested list.</summary>
    private static readonly object?[] FirstListValues = [1, null, LastListValue];

    /// <summary>Checks map order, duplicate keys, nested values, and nulls.</summary>
    /// <param name="file">Whether to use file framing.</param>
    /// <param name="compression">The IPC buffer compression mode.</param>
    /// <returns>The assertion task.</returns>
    [Test]
    [Arguments(false, ArrowIpcCompression.None)]
    [Arguments(false, ArrowIpcCompression.Lz4)]
    [Arguments(false, ArrowIpcCompression.Zstandard)]
    [Arguments(true, ArrowIpcCompression.None)]
    [Arguments(true, ArrowIpcCompression.Lz4)]
    [Arguments(true, ArrowIpcCompression.Zstandard)]
    public async Task RoundTripsOrderedMaps(bool file, ArrowIpcCompression compression)
    {
        var schema = new Dictionary<string, ArrowNestedType>
        {
            [Numbers] = ArrowNestedType.Map(ArrowNestedType.Scalar(typeof(int)), ArrowNestedType.Scalar(typeof(string))),
            [Lists] = ArrowNestedType.Map(ArrowNestedType.Scalar(typeof(string)), ArrowNestedType.List(ArrowNestedType.Scalar(typeof(int)))),
        };
        IReadOnlyDictionary<string, object?>[] rows =
        [
            new Dictionary<string, object?> { [Numbers] = null, [Lists] = null },
            new Dictionary<string, object?> { [Numbers] = Array.Empty<KeyValuePair<object, object?>>(), [Lists] = Array.Empty<KeyValuePair<object, object?>>() },
            new Dictionary<string, object?>
            {
                [Numbers] = new KeyValuePair<object, object?>[]
                {
                    new(DuplicateKey, "first"),
                    new(OtherKey, null),
                    new(DuplicateKey, "last"),
                },
                [Lists] = new KeyValuePair<object, object?>[]
                {
                    new(RepeatedKey, FirstListValues),
                    new("empty", Array.Empty<object?>()),
                    new(RepeatedKey, null),
                },
            },
        ];

        await using var stream = new MemoryStream();
        var written = file
            ? await ArrowIpc.WriteNestedFileAsync(rows.ToAsyncEnumerable(), schema, compression, stream, CancellationToken.None)
            : await ArrowIpc.WriteNestedStreamAsync(rows.ToAsyncEnumerable(), schema, compression, stream, CancellationToken.None);
        await Assert.That(written).IsEqualTo(RowCount);
        stream.Position = 0;
        var actual = await (file
            ? ArrowIpc.ReadFileAsync(stream, CancellationToken.None)
            : ArrowIpc.ReadStreamAsync(stream, CancellationToken.None)).ToArrayAsync();

        await Assert.That(actual.Length).IsEqualTo((int)RowCount);
        await Assert.That(actual[0][Numbers]).IsNull();
        await Assert.That(actual[0][Lists]).IsNull();
        await Assert.That(((KeyValuePair<object, object?>[])actual[1][Numbers]!).Length).IsEqualTo(0);
        await Assert.That(((KeyValuePair<object, object?>[])actual[1][Lists]!).Length).IsEqualTo(0);

        await AssertNumbersAsync((KeyValuePair<object, object?>[])actual[2][Numbers]!);
        await AssertListsAsync((KeyValuePair<object, object?>[])actual[2][Lists]!);
    }

    /// <summary>Checks the integer-keyed map entries in order.</summary>
    /// <param name="numbers">The decoded map.</param>
    /// <returns>The assertion task.</returns>
    private static async Task AssertNumbersAsync(KeyValuePair<object, object?>[] numbers)
    {
        await Assert.That(numbers.Length).IsEqualTo(EntryCount);
        await Assert.That(numbers[0].Key).IsEqualTo(DuplicateKey);
        await Assert.That(numbers[0].Value).IsEqualTo("first");
        await Assert.That(numbers[1].Key).IsEqualTo(OtherKey);
        await Assert.That(numbers[1].Value).IsNull();
        await Assert.That(numbers[2].Key).IsEqualTo(DuplicateKey);
        await Assert.That(numbers[2].Value).IsEqualTo("last");
    }

    /// <summary>Checks the string-keyed map and nested list values.</summary>
    /// <param name="lists">The decoded map.</param>
    /// <returns>The assertion task.</returns>
    private static async Task AssertListsAsync(KeyValuePair<object, object?>[] lists)
    {
        await Assert.That(lists.Length).IsEqualTo(EntryCount);
        await Assert.That(lists[0].Key).IsEqualTo(RepeatedKey);
        var firstList = (object?[])lists[0].Value!;
        await Assert.That(firstList.Length).IsEqualTo(ListLength);
        await Assert.That(firstList[0]).IsEqualTo(1);
        await Assert.That(firstList[1]).IsNull();
        await Assert.That(firstList[2]).IsEqualTo(LastListValue);
        await Assert.That(lists[1].Key).IsEqualTo("empty");
        await Assert.That(((object?[])lists[1].Value!).Length).IsEqualTo(0);
        await Assert.That(lists[2].Key).IsEqualTo(RepeatedKey);
        await Assert.That(lists[2].Value).IsNull();
    }
}
