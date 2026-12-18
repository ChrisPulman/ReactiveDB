// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Reads all-null logical columns.</summary>
public static partial class Parquet
{
    /// <summary>The UNKNOWN logical type union field.</summary>
    private const int ReadUnknownAnnotation = 11;

    /// <summary>Validates an UNKNOWN logical column and its decoded values.</summary>
    /// <param name="field">The schema field.</param>
    /// <param name="physical">The physical type identifier.</param>
    /// <param name="values">The decoded values, including undefined placeholders.</param>
    /// <returns>Whether the field is annotated UNKNOWN.</returns>
    /// <exception cref="FormatException">The annotation or values are invalid.</exception>
    internal static bool ReadUnknown(Dictionary<int, object> field, long physical, object?[] values)
    {
        ArgumentNullException.ThrowIfNull(field);
        ArgumentNullException.ThrowIfNull(values);
        if (!field.TryGetValue(ReadLogicalTypeField, out var logical) || !ReadStruct(logical).ContainsKey(ReadUnknownAnnotation))
        {
            return false;
        }

        ValidateUnknown(field, physical, ReadStruct(logical));

        foreach (var value in values)
        {
            if (value is not null)
            {
                throw new FormatException("UNKNOWN logical columns cannot contain defined values.");
            }
        }

        return true;
    }

    /// <summary>Validates the annotation metadata.</summary>
    /// <param name="field">The schema field.</param>
    /// <param name="physical">The physical type.</param>
    /// <param name="annotation">The logical type union.</param>
    /// <exception cref="FormatException">The metadata is invalid.</exception>
    private static void ValidateUnknown(Dictionary<int, object> field, long physical, Dictionary<int, object> annotation)
    {
        var repetition = ReadNumber(field, ReadValue3);
        if (annotation.Count != 1 || ReadStruct(annotation[ReadUnknownAnnotation]).Count != 0 || field.ContainsKey(ReadValue6)
            || physical is < 0 or > ReadValue7 || repetition is < 0 or > ReadValue2)
        {
            throw new FormatException("Invalid UNKNOWN logical annotation.");
        }
    }
}
