// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Reads Hive-style partition metadata from relative file paths.</summary>
internal static class SqlFilePartitions
{
    /// <summary>Conventional Hive representation of a null partition value.</summary>
    private const string NullPartition = "__HIVE_DEFAULT_PARTITION__";

    /// <summary>Extracts partition fields from directory components, excluding the file name.</summary>
    /// <param name="relativePath">Root-relative file path with forward-slash separators.</param>
    /// <returns>Decoded partition values by case-insensitive key.</returns>
    /// <exception cref="ArgumentNullException">The path is null.</exception>
    /// <exception cref="FormatException">A partition key is empty or repeated.</exception>
    internal static Dictionary<string, string?> Read(string relativePath)
    {
        ArgumentNullException.ThrowIfNull(relativePath);
        var result = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        var start = 0;
        while (relativePath.IndexOf('/', start) is var end && end >= 0)
        {
            var segment = relativePath.AsSpan(start, end - start);
            var separator = segment.IndexOf('=');
            if (separator >= 0)
            {
                Add(result, segment, separator);
            }

            start = end + 1;
        }

        return result;
    }

    /// <summary>Adds one decoded directory partition.</summary>
    /// <param name="result">Accumulated fields.</param>
    /// <param name="segment">Encoded directory component.</param>
    /// <param name="separator">Position of its first equals sign.</param>
    /// <exception cref="FormatException">The decoded key is empty or duplicated.</exception>
    private static void Add(Dictionary<string, string?> result, ReadOnlySpan<char> segment, int separator)
    {
        var key = Uri.UnescapeDataString(segment[..separator]);
        if (key.Length == 0)
        {
            throw new FormatException("Partition keys cannot be empty.");
        }

        var decoded = Uri.UnescapeDataString(segment[(separator + 1)..]);
        var value = decoded.Equals(NullPartition, StringComparison.Ordinal) ? null : decoded;
        if (!result.TryAdd(key, value))
        {
            throw new FormatException("Partition keys cannot be duplicated.");
        }
    }
}
