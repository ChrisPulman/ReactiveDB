// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Reads physical values beneath future logical annotations.</summary>
public static partial class Parquet
{
    /// <summary>The highest currently specified logical union identifier.</summary>
    private const int ReadLastKnownLogical = 20;

    /// <summary>Falls back to physical decoding for a future logical union member.</summary>
    /// <param name="field">The schema field.</param>
    /// <param name="physical">The physical type.</param>
    /// <param name="values">The decoded values.</param>
    /// <returns>Whether a future logical annotation was handled.</returns>
    internal static bool ReadFutureLogical(Dictionary<int, object> field, long physical, object?[] values)
    {
        ArgumentNullException.ThrowIfNull(field);
        ArgumentNullException.ThrowIfNull(values);
        if (!field.TryGetValue(ReadLogicalTypeField, out var logical))
        {
            return false;
        }

        var annotation = ReadStruct(logical);
        if (annotation.Count != 1)
        {
            return false;
        }

        using var entry = annotation.GetEnumerator();
        _ = entry.MoveNext();
        if (entry.Current.Key <= ReadLastKnownLogical)
        {
            return false;
        }

        _ = ReadStruct(entry.Current.Value);
        var fallback = new Dictionary<int, object>(field);
        _ = fallback.Remove(ReadLogicalTypeField);
        ReadConvert(fallback, physical, values);
        return true;
    }

    /// <summary>Applies an explicit future annotation policy before binding or reading data pages.</summary>
    /// <param name="field">Enumeration-owned schema field.</param>
    /// <param name="logical">Logical annotation identifier.</param>
    /// <param name="path">Path to the field.</param>
    /// <param name="raw">Explicit raw or strict mode, or null for compatibility.</param>
    /// <returns>Whether the SQL declaration should use the raw physical type.</returns>
    /// <exception cref="FormatException">The future annotation cannot be used in the selected mode.</exception>
    private static bool ApplyFutureLogicalPolicy(Dictionary<int, object> field, int? logical, string[] path, bool? raw)
    {
        if (!raw.HasValue || logical is not > ReadLastKnownLogical)
        {
            return false;
        }

        if (!raw.Value || !field.ContainsKey(1))
        {
            throw new FormatException($"Unsupported Parquet logical type {logical} at '{string.Join('.', path)}'.");
        }

        // Keep the logical identifier so statistics cannot assume unannotated ordering.
        _ = field.Remove(ReadValue6);
        return true;
    }

    /// <summary>Routes future annotations and existing scalar logical conversions.</summary>
    /// <param name="field">The schema field.</param>
    /// <param name="physical">The physical type.</param>
    /// <param name="values">The decoded values.</param>
    /// <returns>Whether a logical conversion was handled.</returns>
    private static bool ReadFutureOrScalarLogical(Dictionary<int, object> field, long physical, object?[] values) =>
        ReadFutureLogical(field, physical, values) || ReadDecimal(field, physical, values) || ReadConvertDate(field, physical, values)
        || ReadConvertTime(field, physical, values);
}
