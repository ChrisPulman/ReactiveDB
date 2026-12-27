// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Resolves dictionary dependencies when materializing a record batch.</summary>
public static partial class ArrowIpc
{
    /// <summary>Resolves a nested dictionary index using the state visible to the current record batch.</summary>
    /// <param name="index">The stored index.</param>
    /// <param name="dictionaries">Current dictionaries.</param>
    /// <param name="remaining">Remaining expansion allowance.</param>
    /// <returns>An owned resolved value.</returns>
    /// <exception cref="FormatException">A dependency or index is invalid.</exception>
    private static object? ResolveDictionaryIndex(in DictionaryIndex index, Dictionary<long, List<object?>> dictionaries, ref long remaining)
    {
        var values = dictionaries.GetValueOrDefault(index.Id);
        if (values is null || index.Index >= values.Count)
        {
            throw new FormatException($"Arrow record batch {index.Ordinal}, field '{index.Name}' has an invalid index for dictionary {index.Id}.");
        }

        // References follow proper descendants in the bounded schema.
        // Matching value layouts for shared IDs prevent cycles.
        return CopyNested(values[index.Index], ref remaining, dictionaries);
    }

    /// <summary>Resolves map entry dictionaries without exposing internal references.</summary>
    /// <param name="map">Deferred map entries.</param>
    /// <param name="dictionaries">Current dictionaries.</param>
    /// <param name="remaining">Remaining expansion allowance.</param>
    /// <returns>Owned ordered map entries.</returns>
    /// <exception cref="FormatException">An entry or key is null.</exception>
    private static KeyValuePair<object, object?>[] ResolveDictionaryMap(DictionaryMapEntries map, Dictionary<long, List<object?>> dictionaries, ref long remaining)
    {
        ChargeCopy((long)map.Entries.Length * PairWords * IntPtr.Size, ref remaining);
        var result = new KeyValuePair<object, object?>[map.Entries.Length];
        for (var index = 0; index < result.Length; index++)
        {
            if (CopyNested(map.Entries[index], ref remaining, dictionaries) is not Dictionary<string, object?> entry || entry[map.KeyName] is not { } key)
            {
                throw new FormatException("Arrow map entries and keys cannot be null.");
            }

            result[index] = new(key, entry[map.ValueName]);
        }

        return result;
    }

    /// <summary>Preserves an index within a dictionary value until a record batch uses it.</summary>
    /// <param name="Id">Dictionary identifier.</param>
    /// <param name="Index">Validated nonnegative index.</param>
    /// <param name="Name">Field name for diagnostics.</param>
    /// <param name="Ordinal">Batch ordinal for diagnostics.</param>
    private readonly record struct DictionaryIndex(long Id, int Index, string Name, long Ordinal);

    /// <summary>Preserves dictionary encoded map-entry structs until their dictionary is visible.</summary>
    /// <param name="Entries">Deferred entry values.</param>
    /// <param name="KeyName">Entry key field name.</param>
    /// <param name="ValueName">Entry value field name.</param>
    private sealed record DictionaryMapEntries(object?[] Entries, string KeyName, string ValueName);
}
