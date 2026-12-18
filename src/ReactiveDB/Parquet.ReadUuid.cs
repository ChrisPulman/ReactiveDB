// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Reads UUID logical annotations.</summary>
public static partial class Parquet
{
    /// <summary>UUID union field identifier.</summary>
    private const int ReadUuidAnnotation = 14;

    /// <summary>UUID byte width.</summary>
    private const int ReadUuidWidth = 16;

    /// <summary>Routes UUID conversion before other logical conversions.</summary>
    /// <param name="field">The schema field.</param>
    /// <param name="physical">The physical type.</param>
    /// <param name="width">The fixed byte width.</param>
    /// <param name="values">The decoded values.</param>
    internal static void ReadUuidOrConvert(Dictionary<int, object> field, long physical, int width, object?[] values)
    {
        if (!ReadFutureLogical(field, physical, values) && !ReadFloat16(field, physical, width, values) && !ReadUuid(field, physical, width, values))
        {
            ReadConvert(field, physical, values);
        }
    }

    /// <summary>Converts UUID logical values from network byte order.</summary>
    /// <param name="field">The schema field.</param>
    /// <param name="physical">The physical type.</param>
    /// <param name="width">The fixed byte width.</param>
    /// <param name="values">The decoded values.</param>
    /// <returns>Whether the field has a UUID annotation.</returns>
    /// <exception cref="FormatException">The UUID metadata or value is malformed.</exception>
    internal static bool ReadUuid(Dictionary<int, object> field, long physical, int width, object?[] values)
    {
        ArgumentNullException.ThrowIfNull(field);
        ArgumentNullException.ThrowIfNull(values);
        if (!field.TryGetValue(ReadLogicalTypeField, out var logical) || !ReadStruct(logical).ContainsKey(ReadUuidAnnotation))
        {
            return false;
        }

        var annotation = ReadStruct(logical);
        if (annotation.Count != 1 || ReadStruct(annotation[ReadUuidAnnotation]).Count != 0 || physical != ReadValue7 || width != ReadUuidWidth || field.ContainsKey(ReadValue6))
        {
            throw new FormatException("Invalid UUID logical annotation.");
        }

        ReadUuidValues(values);
        return true;
    }

    /// <summary>Converts decoded UUID values.</summary>
    /// <param name="values">The decoded values.</param>
    /// <exception cref="FormatException">A value is malformed.</exception>
    private static void ReadUuidValues(object?[] values)
    {
        for (var index = 0; index < values.Length; index++)
        {
            if (values[index] is null)
            {
                continue;
            }

            if (values[index] is not byte[] bytes || bytes.Length != ReadUuidWidth)
            {
                throw new FormatException("Invalid UUID value width.");
            }

            values[index] = new Guid(bytes, bigEndian: true);
        }
    }
}
