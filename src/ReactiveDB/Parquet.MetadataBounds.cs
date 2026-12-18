// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Decodes footer bounds only when a matching supported schema is available.</summary>
public static partial class Parquet
{
    /// <summary>Attaches decoded values without affecting raw metadata availability.</summary>
    /// <param name="column">Captured column.</param>
    /// <param name="metadata">File footer.</param>
    /// <returns>Column with supported decoded bounds.</returns>
    private static ParquetColumnMetadata DecodeMetadataStatistics(ParquetColumnMetadata column, Dictionary<int, object> metadata)
    {
        if (!metadata.ContainsKey(ReadValue2) || column.Path.Count != 1)
        {
            return column;
        }

        foreach (var element in ReadList(metadata, ReadValue2))
        {
            var field = ReadStruct(element);
            if (MetadataBoundMatches(column, field))
            {
                return column with
                {
                    Minimum = DecodeMetadataBound(column.Statistics?.LegacyMin, field),
                    Maximum = DecodeMetadataBound(column.Statistics?.LegacyMax, field),
                    MinimumValue = DecodeMetadataBound(column.Statistics?.MinValue, field),
                    MaximumValue = DecodeMetadataBound(column.Statistics?.MaxValue, field),
                };
            }
        }

        return column;
    }

    /// <summary>Checks the declared leaf identity and physical type.</summary>
    /// <param name="column">Captured column.</param>
    /// <param name="field">Schema element.</param>
    /// <returns>Whether the field matches.</returns>
    private static bool MetadataBoundMatches(ParquetColumnMetadata column, Dictionary<int, object> field) =>
        field.ContainsKey(1) && column.PhysicalType == ReadNumber(field, 1) && ReadTextValue(field.GetValueOrDefault(ReadValue4)) == column.Path[0];

    /// <summary>Decodes one PLAIN bound and validates logical annotations.</summary>
    /// <param name="bound">Stored bytes.</param>
    /// <param name="field">Matching schema leaf.</param>
    /// <returns>Decoded value, or null for absent or unsupported values.</returns>
    private static object? DecodeMetadataBound(IReadOnlyList<byte>? bound, Dictionary<int, object> field)
    {
        if (bound is null)
        {
            return null;
        }

        try
        {
            var physical = ReadNumber(field, 1);
            if (physical == 0 && bound.Count == 1 && bound[0] > 1)
            {
                return null;
            }

            var type = ReadPhysicalType(physical);
            var width = field.ContainsKey(ReadValue2) ? checked((int)ReadNumber(field, ReadValue2)) : 0;
            var bytes = new byte[bound.Count];
            for (var index = 0; index < bytes.Length; index++)
            {
                bytes[index] = bound[index];
            }

            var values = type == "BYTE_ARRAY" ? new object?[] { bytes } : ParquetPlain.Decode(type, bytes, 1, width);
            ReadUuidOrConvert(field, physical, width, values);
            return values[0];
        }
        catch (Exception exception) when (exception is FormatException or OverflowException or ArgumentException)
        {
            return null;
        }
    }
}
