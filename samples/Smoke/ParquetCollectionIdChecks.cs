// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using ReactiveDB;

namespace Smoke;

/// <summary>Exercises field-ID projection across Parquet collections under Native AOT.</summary>
internal static class ParquetCollectionIdChecks
{
    /// <summary>Writes collection values and verifies whole and descendant projections.</summary>
    /// <returns>Whether the projected shapes and values match.</returns>
    internal static async Task<bool> VerifyAsync()
    {
        const int listId = 10;
        const int elementId = 11;
        const int mapId = 20;
        const int keyId = 21;
        const int valueId = 22;
        ParquetField[] fields =
        [
            ParquetField.List("items", ParquetField.Scalar("element", typeof(int)).WithFieldId(elementId)).WithFieldId(listId),
            ParquetField.Map("attrs", ParquetField.Scalar("key", typeof(string)).WithFieldId(keyId), ParquetField.Scalar("value", typeof(int)).WithFieldId(valueId)).WithFieldId(mapId),
        ];
        IReadOnlyDictionary<string, object?>[] rows =
        [
            new Dictionary<string, object?> { ["items"] = new object?[] { 1, null }, ["attrs"] = new Dictionary<string, object?> { ["a"] = 1, ["b"] = null } },
            new Dictionary<string, object?> { ["items"] = Array.Empty<object>(), ["attrs"] = new Dictionary<string, object?>() },
            new Dictionary<string, object?> { ["items"] = null, ["attrs"] = null },
        ];
        await using var output = new MemoryStream();
        _ = await Parquet.WriteFieldsAsync(rows.ToAsyncEnumerable(), fields, output, CancellationToken.None).ConfigureAwait(false);
        output.Position = 0;
        var projection = new Dictionary<string, int> { ["wholeList"] = listId, ["elements"] = elementId, ["wholeMap"] = mapId, ["keys"] = keyId, ["values"] = valueId };
        var actual = await Parquet.ReadByFieldIdAsync(output, projection, CancellationToken.None).ToArrayAsync().ConfigureAwait(false);
        if (actual is not [{ } first, { } empty, { } missing]
            || first["wholeList"] is not (ImmutableArray<object?> and [1, null])
            || first["elements"] is not (ImmutableArray<object?> and [1, null])
            || first["wholeMap"] is not (IReadOnlyList<KeyValuePair<object, object?>> and [{ Key: "a", Value: 1 }, { Key: "b", Value: null }])
            || first["keys"] is not (ImmutableArray<object?> and ["a", "b"])
            || first["values"] is not (ImmutableArray<object?> and [1, null])
            || empty["wholeList"] is not (ImmutableArray<object?> and []) || empty["elements"] is not (ImmutableArray<object?> and [])
            || empty["wholeMap"] is not (IReadOnlyList<KeyValuePair<object, object?>> and [])
            || empty["keys"] is not (ImmutableArray<object?> and []) || empty["values"] is not (ImmutableArray<object?> and [])
            || missing["wholeList"] is not null || missing["elements"] is not null
            || missing["wholeMap"] is not null || missing["keys"] is not null || missing["values"] is not null)
        {
            return false;
        }

        output.Position = 0;
        var keyOnly = await Parquet.ReadByFieldIdAsync(output, new Dictionary<string, int> { ["keys"] = keyId }, CancellationToken.None).FirstAsync().ConfigureAwait(false);
        output.Position = 0;
        var valueOnly = await Parquet.ReadByFieldIdAsync(output, new Dictionary<string, int> { ["values"] = valueId }, CancellationToken.None).FirstAsync().ConfigureAwait(false);
        return keyOnly["keys"] is (ImmutableArray<object?> and ["a", "b"]) && valueOnly["values"] is (ImmutableArray<object?> and [1, null]);
    }
}
