// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks nested ORC export values and null alignment across stripes.</summary>
public sealed class OrcNestedExportTests
{
    /// <summary>Record count field name.</summary>
    private const string CountField = "count";

    /// <summary>Populated nullable union list.</summary>
    private static readonly object?[] UnionNames = ["one", null, string.Empty];

    /// <summary>Round-trips nested collections, records and tagged values with every codec.</summary>
    /// <param name="compression">Compression applied independently to each stripe.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(OrcCompression.None)]
    [Arguments(OrcCompression.Zlib)]
    [Arguments(OrcCompression.Snappy)]
    [Arguments(OrcCompression.Lzo)]
    [Arguments(OrcCompression.Lz4)]
    [Arguments(OrcCompression.Zstandard)]
    public async Task NestedValuesRoundTripAcrossStripes(OrcCompression compression)
    {
        const int stripeRows = 2;
        const int stripeCount = 4;
        var columns = CreateColumns();
        var input = CreateRows();
        await using var output = new MemoryStream();
        await OrcFile.WriteAsync(output, columns, input.ToAsyncEnumerable(), new OrcWriteOptions { Compression = compression, StripeRows = stripeRows }, CancellationToken.None);
        var metadata = OrcFile.ReadMetadata(output.ToArray());
        await Assert.That(metadata.RowCount).IsEqualTo((ulong)input.Length);
        await Assert.That(metadata.Stripes.Count).IsEqualTo(stripeCount);
        output.Position = 0;
        var actual = await OrcFile.ReadAsync(output, CancellationToken.None).ToArrayAsync();
        await Assert.That(actual.Length).IsEqualTo(input.Length);
        for (var row = 0; row < input.Length; row++)
        {
            await Assert.That(actual[row].Count).IsEqualTo(columns.Length);
            for (var column = 0; column < columns.Length; column++)
            {
                await AssertValueAsync(actual[row][columns[column].Name], input[row][column]);
            }
        }
    }

    /// <summary>Creates the nested schema.</summary>
    /// <returns>Ordered output fields.</returns>
    private static OrcColumn[] CreateColumns()
    {
        OrcColumn[] mapChildren = [new("key", OrcColumnKind.String), new("value", OrcColumnKind.List) { Children = [new("item", OrcColumnKind.Long)] }];
        OrcColumn[] unionChildren = [new("number", OrcColumnKind.Int), new("names", OrcColumnKind.List) { Children = [new("name", OrcColumnKind.String)] }];
        return
        [
            new("items", OrcColumnKind.List) { Children = [new("item", OrcColumnKind.Int)] },
            new("lookup", OrcColumnKind.Map) { Children = mapChildren },
            new("record", OrcColumnKind.Struct) { Children = [new("name", OrcColumnKind.String), new(CountField, OrcColumnKind.Int)] },
            new("choice", OrcColumnKind.Union) { Children = unionChildren },
        ];
    }

    /// <summary>Creates populated, empty and null nested values.</summary>
    /// <returns>Rows in schema order.</returns>
    private static object?[][] CreateRows()
    {
        object?[] populated =
        [
            new object?[] { 1, null, -1 },
            new Dictionary<object, object?> { ["first"] = new object?[] { 1L, null }, ["second"] = null },
            new Dictionary<string, object?>(StringComparer.Ordinal) { [CountField] = 1, ["name"] = "α" },
            new OrcUnion(1, UnionNames),
        ];
        return
        [
            [null, null, null, null],
            [Array.Empty<object?>(), new Dictionary<object, object?>(), new Dictionary<string, object?> { ["name"] = null, [CountField] = null }, new OrcUnion(0, null)],
            populated,
            [new object?[] { null }, new Dictionary<object, object?> { ["empty"] = Array.Empty<object?>() }, null, new OrcUnion(1, Array.Empty<object?>())],
            [null, new Dictionary<object, object?>(), new Dictionary<string, object?> { ["name"] = string.Empty, [CountField] = -1 }, new OrcUnion(0, -1)],
            [new object?[] { 0 }, null, new Dictionary<string, object?> { ["name"] = null, [CountField] = 0 }, new OrcUnion(1, null)],
            [Array.Empty<object?>(), new Dictionary<object, object?> { ["last"] = new object?[] { long.MaxValue } }, null, null],
        ];
    }

    /// <summary>Compares recursively while preserving exact reader CLR representations.</summary>
    /// <param name="actual">Decoded value.</param>
    /// <param name="expected">Original value.</param>
    /// <returns>Assertion completion.</returns>
    private static async Task AssertValueAsync(object? actual, object? expected)
    {
        if (expected is null)
        {
            await Assert.That(actual).IsNull();
            return;
        }

        await Assert.That(actual).IsNotNull();
        var nonNullActual = actual!;
        await Assert.That(nonNullActual.GetType()).IsEqualTo(expected.GetType());
        switch (expected)
        {
            case object?[] items:
            {
                var actualItems = (object?[])nonNullActual;
                await Assert.That(actualItems.Length).IsEqualTo(items.Length);
                for (var index = 0; index < items.Length; index++)
                {
                    await AssertValueAsync(actualItems[index], items[index]);
                }

                break;
            }

            case Dictionary<object, object?> map:
            {
                await AssertDictionaryAsync((Dictionary<object, object?>)nonNullActual, map);
                break;
            }

            case Dictionary<string, object?> record:
            {
                await AssertDictionaryAsync((Dictionary<string, object?>)nonNullActual, record);
                break;
            }

            case OrcUnion union:
            {
                var actualUnion = (OrcUnion)nonNullActual;
                await Assert.That(actualUnion.Tag).IsEqualTo(union.Tag);
                await AssertValueAsync(actualUnion.Value, union.Value);
                break;
            }

            default:
            {
                await Assert.That(actual).IsEqualTo(expected);
                break;
            }
        }
    }

    /// <summary>Compares dictionary keys and recursively compares values.</summary>
    /// <typeparam name="TKey">The exact key type.</typeparam>
    /// <param name="actual">Decoded dictionary.</param>
    /// <param name="expected">Original dictionary.</param>
    /// <returns>Assertion completion.</returns>
    private static async Task AssertDictionaryAsync<TKey>(Dictionary<TKey, object?> actual, Dictionary<TKey, object?> expected)
        where TKey : notnull
    {
        await Assert.That(actual.Count).IsEqualTo(expected.Count);
        foreach (var pair in expected)
        {
            await Assert.That(actual.ContainsKey(pair.Key)).IsTrue();
            await AssertValueAsync(actual[pair.Key], pair.Value);
        }
    }
}
