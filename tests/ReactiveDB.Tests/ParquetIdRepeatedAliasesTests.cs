// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Immutable;

namespace ReactiveDB.Tests;

/// <summary>Checks repeated field identity across aliases and renamed stored schemas.</summary>
public sealed class ParquetIdRepeatedAliasesTests
{
    /// <summary>Fixture name for sibling.</summary>
    private const string SiblingName = "sibling";

    /// <summary>A signed identifier that remains stable across files.</summary>
    private const int ReadingId = -17;

    /// <summary>Identifier of the case-distinct sibling.</summary>
    private const int OtherId = 23;

    /// <summary>A second sample value.</summary>
    private const int SecondValue = 2;

    /// <summary>A sibling value distinct from the selected reading.</summary>
    private const int OtherValue = 42;

    /// <summary>Each alias receives the same ordered repeated values regardless of stored names.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RepeatedAliasesSurviveRenamesAndExactStoredNames()
    {
        await using var first = await WriteFileAsync("old.items", "Reading", "reading");
        await using var second = await WriteFileAsync("New.Items", "new.reading", "New.Reading");
        var aliases = new Dictionary<string, int> { ["value"] = ReadingId, ["VALUE"] = ReadingId, ["value.copy"] = ReadingId, [SiblingName] = OtherId };

        foreach (var stream in new[] { first, second })
        {
            var rows = await Parquet.ReadByFieldIdAsync(stream, aliases, CancellationToken.None).ToArrayAsync();
            const int rowCount = 3;
            await Assert.That(rows.Length).IsEqualTo(rowCount);
            foreach (var alias in new[] { "value", "VALUE", "value.copy" })
            {
                await Assert.That(rows[0][alias] is ImmutableArray<object?>).IsTrue();
                await Assert.That(ParquetValueText.Render(rows[0][alias])).IsEqualTo("[1,null,2]");
                await Assert.That(ParquetValueText.Render(rows[1][alias])).IsEqualTo("[]");
                await Assert.That(rows[2][alias]).IsNull();
            }

            await Assert.That(ParquetValueText.Render(rows[0][SiblingName])).IsEqualTo("[42,null,42]");
            await Assert.That(ParquetValueText.Render(rows[1][SiblingName])).IsEqualTo("[]");
            await Assert.That(rows[2][SiblingName]).IsNull();
        }
    }

    /// <summary>Writes a list of structs with an optional element and distinct leaf names.</summary>
    /// <param name="listName">Stored collection name.</param>
    /// <param name="readingName">Stored reading name.</param>
    /// <param name="otherName">Stored sibling name.</param>
    /// <returns>An independent Parquet stream.</returns>
    private static async Task<MemoryStream> WriteFileAsync(string listName, string readingName, string otherName)
    {
        ParquetField[] fields =
        [
            ParquetField.List(listName, ParquetField.Struct(
            "element",
            [
                ParquetField.Scalar(readingName, typeof(int)).WithFieldId(ReadingId),
                ParquetField.Scalar(otherName, typeof(int)).WithFieldId(OtherId),
            ])),
        ];
        IReadOnlyDictionary<string, object?>[] rows =
        [
            new Dictionary<string, object?>
            {
                [listName] = new object?[]
                {
                    new Dictionary<string, object?> { [readingName] = 1, [otherName] = OtherValue },
                    null,
                    new Dictionary<string, object?> { [readingName] = SecondValue, [otherName] = OtherValue },
                },
            },
            new Dictionary<string, object?> { [listName] = Array.Empty<object?>() },
            new Dictionary<string, object?> { [listName] = null },
        ];
        var stream = new MemoryStream();
        await Parquet.WriteFieldsAsync(rows.ToAsyncEnumerable(), fields, stream, CancellationToken.None);
        stream.Position = 0;
        return stream;
    }
}
