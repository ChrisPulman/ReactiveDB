// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>DATE annotation validation and Gregorian conversion.</summary>
public static partial class Parquet
{
    /// <summary>The Unix epoch calendar year.</summary>
    private const int ReadDateEpochYear = 1970;

    /// <summary>Validates DATE annotations and converts signed epoch days.</summary>
    /// <param name="field">Column schema metadata.</param>
    /// <param name="physical">Physical type identifier.</param>
    /// <param name="values">Decoded physical values, retaining nulls.</param>
    /// <returns>Whether the column carries a DATE annotation.</returns>
    /// <exception cref="FormatException">DATE metadata or values are invalid.</exception>
    private static bool ReadConvertDate(Dictionary<int, object> field, long physical, object?[] values)
    {
        var converted = field.ContainsKey(ReadValue6) ? ReadNumber(field, ReadValue6) : -1;
        var logical = field.TryGetValue(ReadLogicalTypeField, out var annotation) ? ReadStruct(annotation) : null;
        var logicalDate = logical?.ContainsKey(ReadValue6) == true;
        if (converted != ReadValue6 && !logicalDate)
        {
            return false;
        }

        ReadValidateDate(field, physical, logical, logicalDate, converted);
        ReadDateValues(values);
        return true;
    }

    /// <summary>Validates the DATE physical type and annotation agreement.</summary>
    /// <param name="field">Schema metadata.</param>
    /// <param name="physical">Physical type.</param>
    /// <param name="logical">Logical union, when present.</param>
    /// <param name="logicalDate">Whether the union contains DATE.</param>
    /// <param name="converted">Legacy annotation.</param>
    /// <exception cref="FormatException">Metadata is invalid.</exception>
    private static void ReadValidateDate(Dictionary<int, object> field, long physical, Dictionary<int, object>? logical, bool logicalDate, long converted)
    {
        if (physical != 1 || (field.ContainsKey(ReadValue6) && converted != ReadValue6))
        {
            throw new FormatException("DATE requires INT32 and matching converted metadata.");
        }

        if (logical is not null && (logical.Count != 1 || !logicalDate || ReadStruct(logical[ReadValue6]).Count != 0))
        {
            throw new FormatException("DATE requires an empty logical annotation.");
        }
    }

    /// <summary>Converts non-null epoch days within the Gregorian range.</summary>
    /// <param name="values">Decoded physical values.</param>
    /// <exception cref="FormatException">A date is out of range.</exception>
    private static void ReadDateValues(object?[] values)
    {
        var epoch = new DateOnly(ReadDateEpochYear, 1, 1).DayNumber;
        for (var row = 0; row < values.Length; row++)
        {
            if (values[row] is not int days)
            {
                continue;
            }

            var dayNumber = (long)epoch + days;
            if (dayNumber < DateOnly.MinValue.DayNumber || dayNumber > DateOnly.MaxValue.DayNumber)
            {
                throw new FormatException("DATE is outside the supported Gregorian range.");
            }

            values[row] = DateOnly.FromDayNumber((int)dayNumber);
        }
    }
}
