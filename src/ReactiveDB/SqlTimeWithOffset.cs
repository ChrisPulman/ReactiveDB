// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Binds offset clock conversions and sortable keys.</summary>
internal static class SqlTimeWithOffset
{
    /// <summary>Converts an offset clock scalar.</summary>
    /// <param name="value">Input scalar.</param>
    /// <returns>Offset clock or null.</returns>
    internal static object? Convert(object value) => value switch
    {
        SqlEndOfDay => new TimeWithOffset(TimeSpan.MicrosecondsPerDay, SqlSessionZone.Active?.OffsetSeconds ?? 0),
        TimeWithOffset => value,
        TimeOnly clock => new TimeWithOffset(clock.Ticks / TimeSpan.TicksPerMicrosecond, SqlSessionZone.Active?.OffsetSeconds ?? 0),
        string text when TimeWithOffset.TryParse(text, out var parsed) => parsed,
        _ => null,
    };

    /// <summary>Normalizes the end of day boundary to the shared clock type.</summary>
    /// <param name="value">Scalar value.</param>
    /// <returns>The inference type.</returns>
    internal static Type ClockType(object value) => value is SqlEndOfDay ? typeof(TimeOnly) : value.GetType();

    /// <summary>Binds the sortable key function.</summary>
    /// <typeparam name="T">Row type.</typeparam>
    /// <param name="name">Function name.</param>
    /// <param name="args">Bound operands.</param>
    /// <returns>Bound key reader or null.</returns>
    /// <exception cref="FormatException">Invalid argument count.</exception>
    internal static Func<T, object?>? Bind<T>(string name, List<Func<T, object?>> args)
    {
        if (name != "TIMETZ_BYTE_COMPARABLE")
        {
            return null;
        }

        if (args.Count != 1)
        {
            throw new FormatException("TIMETZ_BYTE_COMPARABLE requires one argument.");
        }

        return SqlDeclaredReader<T>.Bind(Read, "UBIGINT");

        object? Read(T row)
        {
            var value = args[0](row);
            if (value is null)
            {
                return null;
            }

            return value is TimeWithOffset clock ? clock.ComparisonKey : throw new FormatException("Expected TIME WITH TIME ZONE.");
        }
    }
}
