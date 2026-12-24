// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Validates and orders equality-delete field identifiers.</summary>
internal static class IcebergEqualityIds
{
    /// <summary>The maximum number of equality fields in a delete file.</summary>
    private const int MaximumFields = 256;

    /// <summary>Parses the required equality field identifiers from a decoded Avro file descriptor.</summary>
    /// <param name="file">The decoded file descriptor.</param>
    /// <returns>The unique positive field identifiers in ascending order.</returns>
    /// <exception cref="FormatException">The field is missing, empty, or contains invalid or duplicate identifiers.</exception>
    /// <exception cref="InvalidDataException">The array exceeds the equality field limit.</exception>
    internal static int[] Parse(IReadOnlyDictionary<string, object?> file)
    {
        if (!file.TryGetValue("equality_ids", out var value) || value is not object?[] ids || ids.Length == 0)
        {
            throw new FormatException("Iceberg equality_ids must be a non-empty Avro array.");
        }

        if (ids.Length > MaximumFields)
        {
            throw new InvalidDataException("Iceberg equality_ids exceeds the field limit.");
        }

        var result = new int[ids.Length];
        var seen = new HashSet<int>();
        for (var index = 0; index < ids.Length; index++)
        {
            if (ids[index] is not int id || id <= 0 || !seen.Add(id))
            {
                throw new FormatException("Iceberg equality_ids must contain unique positive integers.");
            }

            result[index] = id;
        }

        Array.Sort(result);
        return result;
    }
}
