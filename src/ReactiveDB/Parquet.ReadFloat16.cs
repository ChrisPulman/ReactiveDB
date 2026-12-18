// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Reads FLOAT16 logical annotations.</summary>
public static partial class Parquet
{
    /// <summary>FLOAT16 union field identifier.</summary>
    private const int ReadFloat16Annotation = 15;

    /// <summary>FLOAT16 byte width.</summary>
    private const int ReadFloat16Width = 2;

    /// <summary>Converts FLOAT16 logical values from IEEE little endian.</summary>
    /// <param name="field">The schema field.</param>
    /// <param name="physical">The physical type.</param>
    /// <param name="width">The fixed byte width.</param>
    /// <param name="values">The decoded values.</param>
    /// <returns>Whether the field has a FLOAT16 annotation.</returns>
    /// <exception cref="FormatException">The FLOAT16 metadata or value is malformed.</exception>
    internal static bool ReadFloat16(Dictionary<int, object> field, long physical, int width, object?[] values)
    {
        ArgumentNullException.ThrowIfNull(field);
        ArgumentNullException.ThrowIfNull(values);
        if (!field.TryGetValue(ReadLogicalTypeField, out var logical) || !ReadStruct(logical).ContainsKey(ReadFloat16Annotation))
        {
            return false;
        }

        var annotation = ReadStruct(logical);
        if (annotation.Count != 1 || ReadStruct(annotation[ReadFloat16Annotation]).Count != 0 || physical != ReadValue7 || width != ReadFloat16Width || field.ContainsKey(ReadValue6))
        {
            throw new FormatException("Invalid FLOAT16 logical annotation.");
        }

        ReadFloat16Values(values);
        return true;
    }

    /// <summary>Converts decoded FLOAT16 values.</summary>
    /// <param name="values">The decoded values.</param>
    /// <exception cref="FormatException">A value is malformed.</exception>
    private static void ReadFloat16Values(object?[] values)
    {
        for (var index = 0; index < values.Length; index++)
        {
            if (values[index] is null)
            {
                continue;
            }

            if (values[index] is not byte[] bytes || bytes.Length != ReadFloat16Width)
            {
                throw new FormatException("Invalid FLOAT16 value width.");
            }

            values[index] = BitConverter.UInt16BitsToHalf(System.Buffers.Binary.BinaryPrimitives.ReadUInt16LittleEndian(bytes));
        }
    }
}
