// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections;

namespace ReactiveDB;

/// <summary>Creates and recognizes the histogram catch-all boundary.</summary>
internal static class SqlOtherBin
{
    /// <summary>Creates the boundary for a supported SQL value.</summary>
    /// <param name="value">A non-null value determining the SQL type.</param>
    /// <returns>The catch-all boundary.</returns>
    /// <exception cref="FormatException">The value type has no histogram boundary.</exception>
    internal static object For(object value) => value switch
    {
        sbyte => sbyte.MaxValue,
        byte => byte.MaxValue,
        short => short.MaxValue,
        ushort => ushort.MaxValue,
        int => int.MaxValue,
        uint => uint.MaxValue,
        long => long.MaxValue,
        ulong => ulong.MaxValue,
        Int128 => Int128.MaxValue,
        UInt128 => UInt128.MaxValue,
        Half => Half.PositiveInfinity,
        float => float.PositiveInfinity,
        double => double.PositiveInfinity,
        decimal number => Maximum(number.Scale),
        string => string.Empty,
        byte[] => Array.Empty<byte>(),
        DateTime => DateTime.MaxValue,
        DateTimeOffset => DateTimeOffset.MaxValue,
        DateOnly => DateOnly.MaxValue,
        TimeOnly => TimeOnly.MaxValue,
        TimeSpan => TimeSpan.MaxValue,
        SqlStructValue fields => EmptyRecord(fields),
        Blob => new Blob([]),
        IList => Array.Empty<object?>(),
        _ => throw new FormatException("Unsupported histogram boundary type."),
    };

    /// <summary>Recognizes a SQL histogram catch-all boundary.</summary>
    /// <param name="value">Value to inspect.</param>
    /// <returns>A boxed Boolean.</returns>
    internal static object IsOther(object value) => SqlComparison.Box(value switch
    {
        bool or Guid or Interval => false,
        SqlStructValue fields => Empty(fields),
        IList list => list.Count == 0,
        _ => Equals(value, For(value)),
    })!;

    /// <summary>Computes the largest value of an inferred fixed-point domain.</summary>
    /// <param name="scale">Fractional digits.</param>
    /// <returns>Maximum value with the supplied scale.</returns>
    private static decimal Maximum(int scale)
    {
        const decimal radix = 10M;
        var maximum = 9999999999999999999999999999M;
        for (var index = 0; index < scale; index++)
        {
            maximum /= radix;
        }

        return maximum;
    }

    /// <summary>Creates a record with every declared field set to null.</summary>
    /// <param name="fields">Source record.</param>
    /// <returns>Empty record with matching field order.</returns>
    private static SqlStructValue EmptyRecord(SqlStructValue fields)
    {
        var result = new Dictionary<string, object?>(fields.Count, StringComparer.OrdinalIgnoreCase);
        foreach (var key in fields.Keys)
        {
            result.Add(key, null);
        }

        return new(result);
    }

    /// <summary>Checks the null fields of a record sentinel.</summary>
    /// <param name="fields">Record to check.</param>
    /// <returns>True for the catch-all record.</returns>
    private static bool Empty(SqlStructValue fields)
    {
        foreach (var value in fields.Values)
        {
            if (value is not null)
            {
                return false;
            }
        }

        return true;
    }
}
