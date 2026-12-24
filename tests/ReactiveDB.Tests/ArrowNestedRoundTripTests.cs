// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Round trips recursively nested Arrow values through both IPC formats.</summary>
public sealed class ArrowNestedRoundTripTests
{
    /// <summary>Outer list column.</summary>
    private const string Items = "items";

    /// <summary>Fixed-size integer list field.</summary>
    private const string Fixed = "fixed";

    /// <summary>Large string list field.</summary>
    private const string Large = "large";

    /// <summary>Scalar string field.</summary>
    private const string Label = "label";

    /// <summary>Number of elements in each non-null fixed-size list.</summary>
    private const int FixedSize = 3;

    /// <summary>Number of rows in the fixture.</summary>
    private const long RowCount = 4;

    /// <summary>Last integer in the first fixed-size list.</summary>
    private const int FirstFixedLastValue = 3;

    /// <summary>Last integer in the final fixed-size list.</summary>
    private const int LastFixedLastValue = 2;

    /// <summary>First fixed-size list values.</summary>
    private static readonly object?[] FirstFixedValues = [1, null, FirstFixedLastValue];

    /// <summary>Large list values.</summary>
    private static readonly object?[] LargeValues = ["one", null, "東京"];

    /// <summary>Final fixed-size list values.</summary>
    private static readonly object?[] LastFixedValues = [-1, 0, LastFixedLastValue];

    /// <summary>Checks nested lists, structs, scalars, empty lists and nulls.</summary>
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
    public async Task RoundTripsMixedNestedValues(bool file, ArrowIpcCompression compression)
    {
        var rows = CreateRows();
        var schema = CreateSchema();
        await using var stream = new MemoryStream();
        var count = file
            ? await ArrowIpc.WriteNestedFileAsync(rows.ToAsyncEnumerable(), schema, compression, stream, CancellationToken.None)
            : await ArrowIpc.WriteNestedStreamAsync(rows.ToAsyncEnumerable(), schema, compression, stream, CancellationToken.None);
        await Assert.That(count).IsEqualTo(RowCount);
        stream.Position = 0;
        var actual = file
            ? await ArrowIpc.ReadFileAsync(stream, CancellationToken.None).ToArrayAsync()
            : await ArrowIpc.ReadStreamAsync(stream, CancellationToken.None).ToArrayAsync();

        await Assert.That(actual.Length).IsEqualTo((int)RowCount);
        await Assert.That(actual[0][Items]).IsNull();
        await Assert.That(((object?[])actual[1][Items]!).Length).IsEqualTo(0);
        var items = (object?[])actual[2][Items]!;
        await Assert.That(items.Length).IsEqualTo(FixedSize);
        await Assert.That(items[0]).IsNull();
        var first = (Dictionary<string, object?>)items[1]!;
        await Assert.That(((object?[])first[Fixed]!).SequenceEqual(FirstFixedValues)).IsTrue();
        await Assert.That(((object?[])first[Large]!).SequenceEqual(LargeValues)).IsTrue();
        await Assert.That(first[Label]).IsEqualTo("first");
        var second = (Dictionary<string, object?>)items[2]!;
        await Assert.That(second[Fixed]).IsNull();
        await Assert.That(((object?[])second[Large]!).Length).IsEqualTo(0);
        await Assert.That(second[Label]).IsNull();
        var last = (Dictionary<string, object?>)((object?[])actual[3][Items]!)[0]!;
        await Assert.That(((object?[])last[Fixed]!).SequenceEqual(LastFixedValues)).IsTrue();
        await Assert.That(last[Large]).IsNull();
        await Assert.That(last[Label]).IsEqualTo("last");
    }

    /// <summary>Creates the recursive nested schema.</summary>
    /// <returns>The schema.</returns>
    private static Dictionary<string, ArrowNestedType> CreateSchema()
    {
        var schema = new Dictionary<string, ArrowNestedType>
        {
            [Items] = ArrowNestedType.List(ArrowNestedType.Struct(new Dictionary<string, ArrowNestedType>
            {
                [Fixed] = ArrowNestedType.FixedSizeList(ArrowNestedType.Scalar(typeof(int)), FixedSize),
                [Large] = ArrowNestedType.LargeList(ArrowNestedType.Scalar(typeof(string))),
                [Label] = ArrowNestedType.Scalar(typeof(string)),
            })),
        };
        return schema;
    }

    /// <summary>Creates rows containing both null and non-null nested values.</summary>
    /// <returns>The input rows.</returns>
    private static IReadOnlyDictionary<string, object?>[] CreateRows() =>
        [
            new Dictionary<string, object?> { [Items] = null },
            new Dictionary<string, object?> { [Items] = Array.Empty<object?>() },
            new Dictionary<string, object?>
            {
                [Items] = new object?[]
                {
                    null,
                    new Dictionary<string, object?> { [Fixed] = FirstFixedValues, [Large] = LargeValues, [Label] = "first" },
                    new Dictionary<string, object?> { [Fixed] = null, [Large] = Array.Empty<object?>(), [Label] = null },
                },
            },
            new Dictionary<string, object?> { [Items] = new object?[] { new Dictionary<string, object?> { [Fixed] = LastFixedValues, [Large] = null, [Label] = "last" } } },
        ];
}
