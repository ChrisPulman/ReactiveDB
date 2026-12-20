// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using ReactiveDB;

namespace Smoke;

/// <summary>Exercises field-ID projection across Parquet collections under Native AOT.</summary>
internal static class ParquetCollectionIdChecks
{
    /// <summary>Fixture name for items.</summary>
    private const string ItemsName = "items";

    /// <summary>Fixture name for attrs.</summary>
    private const string AttrsName = "attrs";

    /// <summary>Fixture name for wholeMap.</summary>
    private const string WholeMapName = "wholeMap";

    /// <summary>Fixture name for wholeList.</summary>
    private const string WholeListName = "wholeList";

    /// <summary>Fixture name for keys.</summary>
    private const string KeysName = "keys";

    /// <summary>Fixture name for values.</summary>
    private const string ValuesName = "values";

    /// <summary>Fixture name for elements.</summary>
    private const string ElementsName = "elements";

    /// <summary>Writes collection values and verifies whole and descendant projections.</summary>
    /// <returns>Smoke test completion.</returns>
    /// <exception cref="InvalidOperationException">Unexpected collection shape or values.</exception>
    internal static async Task VerifyAsync()
    {
        const int listId = 10;
        const int elementId = 11;
        const int mapId = 20;
        const int keyId = 21;
        const int valueId = 22;
        ParquetField[] fields =
        [
            ParquetField.List(ItemsName, ParquetField.Scalar("element", typeof(int)).WithFieldId(elementId)).WithFieldId(listId),
            ParquetField.Map(AttrsName, ParquetField.Scalar("key", typeof(string)).WithFieldId(keyId), ParquetField.Scalar("value", typeof(int)).WithFieldId(valueId)).WithFieldId(mapId),
        ];
        IReadOnlyDictionary<string, object?>[] rows =
        [
            new Dictionary<string, object?> { [ItemsName] = new object?[] { 1, null }, [AttrsName] = new Dictionary<string, object?> { ["a"] = 1, ["b"] = null } },
            new Dictionary<string, object?> { [ItemsName] = Array.Empty<object>(), [AttrsName] = new Dictionary<string, object?>() },
            new Dictionary<string, object?> { [ItemsName] = null, [AttrsName] = null },
        ];
        await using var output = new MemoryStream();
        _ = await Parquet.WriteFieldsAsync(rows.ToAsyncEnumerable(), fields, output, CancellationToken.None).ConfigureAwait(false);
        output.Position = 0;
        var projection = new Dictionary<string, int> { [WholeListName] = listId, [ElementsName] = elementId, [WholeMapName] = mapId, [KeysName] = keyId, [ValuesName] = valueId };
        var actual = await Parquet.ReadByFieldIdAsync(output, projection, CancellationToken.None).ToArrayAsync().ConfigureAwait(false);
        if (actual is not [var first, var empty, var missing] || !Matches(first) || !IsEmpty(empty) || !IsMissing(missing))
        {
            throw new InvalidOperationException("Invalid Parquet collection projection.");
        }

        output.Position = 0;
        var keyOnly = await Parquet.ReadByFieldIdAsync(output, new Dictionary<string, int> { [KeysName] = keyId }, CancellationToken.None).FirstAsync().ConfigureAwait(false);
        output.Position = 0;
        var valueOnly = await Parquet.ReadByFieldIdAsync(output, new Dictionary<string, int> { [ValuesName] = valueId }, CancellationToken.None).FirstAsync().ConfigureAwait(false);
        if (keyOnly[KeysName] is not (ImmutableArray<object?> and ["a", "b"]) || valueOnly[ValuesName] is not (ImmutableArray<object?> and [1, null]))
        {
            throw new InvalidOperationException("Invalid Parquet map projection.");
        }
    }

    /// <summary>Checks non-empty collections.</summary>
    /// <param name="row">Projected row.</param>
    /// <returns>Whether the collection values agree.</returns>
    private static bool Matches(IReadOnlyDictionary<string, object?> row) =>
        row[WholeListName] is ImmutableArray<object?> and [1, null]
        && row[ElementsName] is ImmutableArray<object?> and [1, null]
        && row[WholeMapName] is IReadOnlyList<KeyValuePair<object, object?>> and [{ Key: "a", Value: 1 }, { Key: "b", Value: null }]
        && row[KeysName] is ImmutableArray<object?> and ["a", "b"]
        && row[ValuesName] is ImmutableArray<object?> and [1, null];

    /// <summary>Checks empty collections.</summary>
    /// <param name="row">Projected row.</param>
    /// <returns>Whether the collections are empty.</returns>
    private static bool IsEmpty(IReadOnlyDictionary<string, object?> row) =>
        row[WholeListName] is ImmutableArray<object?> and [] && row[ElementsName] is ImmutableArray<object?> and []
        && row[WholeMapName] is IReadOnlyList<KeyValuePair<object, object?>> and []
        && row[KeysName] is ImmutableArray<object?> and [] && row[ValuesName] is ImmutableArray<object?> and [];

    /// <summary>Checks null propagation.</summary>
    /// <param name="row">Projected row.</param>
    /// <returns>Whether each field is null.</returns>
    private static bool IsMissing(IReadOnlyDictionary<string, object?> row) =>
        row[WholeListName] is null && row[ElementsName] is null && row[WholeMapName] is null && row[KeysName] is null && row[ValuesName] is null;
}
