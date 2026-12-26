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
    /// <param name="types">Declared partition types. Other partitions are text.</param>
    /// <returns>Decoded partition values by case-insensitive key.</returns>
    /// <exception cref="ArgumentNullException">The path is null.</exception>
    /// <exception cref="FormatException">A partition key is empty or repeated, or a value does not match its type.</exception>
    internal static Dictionary<string, object?> Read(string relativePath, Dictionary<string, SqlColumn>? types = null)
    {
        ArgumentNullException.ThrowIfNull(relativePath);
        var result = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
        var start = 0;
        while (relativePath.IndexOf('/', start) is var end && end >= 0)
        {
            var segment = relativePath.AsSpan(start, end - start);
            var separator = segment.IndexOf('=');
            if (separator >= 0)
            {
                Add(result, segment, separator, types);
            }

            start = end + 1;
        }

        return result;
    }

    /// <summary>Gets the SQL type of a partition column.</summary>
    /// <param name="name">Partition key.</param>
    /// <param name="types">Declared partition types.</param>
    /// <returns>The declared type, or VARCHAR.</returns>
    internal static string Declaration(string name, Dictionary<string, SqlColumn>? types) =>
        types is not null && types.TryGetValue(name, out var type) ? type.TypeName : "VARCHAR";

    /// <summary>Adds one decoded directory partition.</summary>
    /// <param name="result">Accumulated fields.</param>
    /// <param name="segment">Encoded directory component.</param>
    /// <param name="separator">Position of its first equals sign.</param>
    /// <param name="types">Declared partition types.</param>
    /// <exception cref="FormatException">The decoded key is empty or duplicated, or the value does not match its type.</exception>
    private static void Add(Dictionary<string, object?> result, ReadOnlySpan<char> segment, int separator, Dictionary<string, SqlColumn>? types)
    {
        var key = Uri.UnescapeDataString(segment[..separator]);
        if (key.Length == 0)
        {
            throw new FormatException("Partition keys cannot be empty.");
        }

        var decoded = Uri.UnescapeDataString(segment[(separator + 1)..]);
        var value = decoded.Equals(NullPartition, StringComparison.Ordinal) ? null : Convert(key, decoded, types);
        if (!result.TryAdd(key, value))
        {
            throw new FormatException("Partition keys cannot be duplicated.");
        }
    }

    /// <summary>Applies the declared type of a partition.</summary>
    /// <param name="key">Partition key.</param>
    /// <param name="value">Decoded text.</param>
    /// <param name="types">Declared partition types.</param>
    /// <returns>Typed value, or the text when no type is declared.</returns>
    /// <exception cref="FormatException">The value does not match its type.</exception>
    private static object? Convert(string key, string value, Dictionary<string, SqlColumn>? types)
    {
        if (types is null || !types.TryGetValue(key, out var type))
        {
            return value;
        }

        try
        {
            return type.ConvertValue(value);
        }
        catch (Exception exception)
        {
            throw new FormatException($"A value of partition '{key}' does not match its declared type {type.TypeName}.", exception);
        }
    }
}
