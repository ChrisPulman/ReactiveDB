// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections;
using System.Numerics;

namespace ReactiveDB;

/// <summary>Hashes SQL values the same way in every process, runtime and target. Values that are equal as grouping keys hash equally.</summary>
/// <remarks>This is version 1 of the algorithm. A change to any result requires a new version.</remarks>
internal static class SqlValueHash
{
    /// <summary>Kinds of values. The numbers are part of the algorithm.</summary>
    private enum Kind : ulong
    {
        /// <summary>The SQL null.</summary>
        Null = 1,

        /// <summary>Whole number.</summary>
        Integer = 2,

        /// <summary>Number with a fraction.</summary>
        Fraction = 3,

        /// <summary>NaN or an infinity.</summary>
        Nonfinite = 4,

        /// <summary>Text value.</summary>
        Text = 5,

        /// <summary>Binary value.</summary>
        Binary = 6,

        /// <summary>Boolean value.</summary>
        Boolean = 7,

        /// <summary>Date or timestamp.</summary>
        Calendar = 8,

        /// <summary>List or array.</summary>
        List = 9,

        /// <summary>Tuple value.</summary>
        Tuple = 10,

        /// <summary>Record value.</summary>
        Record = 11,

        /// <summary>Map value.</summary>
        Map = 12,

        /// <summary>Tagged union.</summary>
        Union = 13,

        /// <summary>Interval value.</summary>
        Interval = 14,

        /// <summary>Value of another type, by its text.</summary>
        Other = 15,
    }

    /// <summary>Binds a combined hash of one or more values.</summary>
    /// <typeparam name="T">Input row type.</typeparam>
    /// <param name="name">Function name.</param>
    /// <param name="args">Value readers.</param>
    /// <returns>Unsigned 64-bit reader, or null for another function.</returns>
    /// <exception cref="FormatException">No values.</exception>
    internal static Func<T, object?>? Bind<T>(string name, List<Func<T, object?>> args)
    {
        if (name != "HASH")
        {
            return null;
        }

        if (args.Count == 0)
        {
            throw new FormatException("HASH requires at least one value.");
        }

        var policies = args.ConvertAll(SqlCollatedReader<T>.Of);
        return SqlDeclaredReader<T>.Bind(
            row =>
            {
                var state = 0UL;
                for (var index = 0; index < args.Count; index++)
                {
                    var value = args[index](row);
                    state = Combine(state, policies[index].Current is { } policy && SqlCollation.Text(value) is { } text ? Bytes(Kind.Text, policy.SortKey(text)) : Of(value, 0));
                }

                return state;
            },
            "UBIGINT");
    }

    /// <summary>Hashes one value.</summary>
    /// <param name="value">SQL value.</param>
    /// <param name="depth">Nesting depth.</param>
    /// <returns>Hash.</returns>
    private static ulong Of(object? value, int depth) => value switch
    {
        null => Tag(Kind.Null),
        string text => Text(Kind.Text, text),
        bool flag => Combine(Tag(Kind.Boolean), flag ? 1UL : 0UL),
        Interval interval => Integer(Tag(Kind.Interval), interval.Magnitude),
        _ when SqlComparison.IsNumber(value) => Number(value),
        _ when SqlComparison.TryBinary(value, out var bytes) => Bytes(Kind.Binary, bytes),
        _ when SqlExtendedTemporal.IsCalendar(value) => Calendar(value),
        _ => Composite(value, depth),
    };

    /// <summary>Hashes a nested value or a value of a type without an exact form.</summary>
    /// <param name="value">SQL value.</param>
    /// <param name="depth">Nesting depth.</param>
    /// <returns>Hash.</returns>
    private static ulong Composite(object value, int depth)
    {
        SqlKeyComparer.CheckDepth(depth);
        var next = depth + 1;
        return value switch
        {
            Variant variant => Of(variant.Value, next),
            SqlUnion.Value union => Combine(Text(Kind.Union, union.Label.ToUpperInvariant()), Of(union.Member, next)),
            SqlTuple tuple => Tuple(tuple, next),
            SqlMap map => Map(map, next),
            IReadOnlyDictionary<string, object?> record => Record(record, next),
            IList list => List(list, next),
            _ => Text(Kind.Other, SqlMath.Text(value)!),
        };
    }

    /// <summary>Hashes a number by its value, independently of its type and scale.</summary>
    /// <param name="value">SQL number.</param>
    /// <returns>Hash.</returns>
    private static ulong Number(object value)
    {
        if (value is int or long)
        {
            return Integer(Tag(Kind.Integer), Convert.ToInt64(value, System.Globalization.CultureInfo.InvariantCulture));
        }

        BigInteger coefficient;
        int scale;
        if (value is float or double)
        {
            var real = SqlWideMath.ToDouble(value);
            if (!double.IsFinite(real))
            {
                return Combine(Tag(Kind.Nonfinite), double.IsNaN(real) ? 0UL : unchecked((ulong)Math.Sign(real)));
            }

            (coefficient, scale) = SqlRealNumber.Parts(real);
        }
        else
        {
            (coefficient, scale) = SqlExactDecimal.Parts(value);
        }

        const int radix = 10;
        while (scale > 0 && coefficient % radix == 0)
        {
            coefficient /= radix;
            scale--;
        }

        return scale == 0 ? Integer(Tag(Kind.Integer), coefficient) : Integer(Combine(Tag(Kind.Fraction), (ulong)scale), coefficient);
    }

    /// <summary>Adds a whole number.</summary>
    /// <param name="state">Previous state.</param>
    /// <param name="value">Whole number.</param>
    /// <returns>Next state.</returns>
    private static ulong Integer(ulong state, BigInteger value)
    {
        var fits = value >= long.MinValue && value <= long.MaxValue;
        return Combine(state, fits ? unchecked((ulong)(long)value) : Bytes(Kind.Integer, value.ToByteArray()));
    }

    /// <summary>Hashes a date or timestamp by its position on the time line.</summary>
    /// <param name="value">Calendar value.</param>
    /// <returns>Hash.</returns>
    private static ulong Calendar(object value)
    {
        var state = Combine(Tag(Kind.Calendar), SqlExtendedTemporal.Aware(value) ? 1UL : 0UL);
        return value is SqlExtendedTemporal { IsInfinite: true }
            ? Combine(state, Text(Kind.Nonfinite, SqlMath.Text(value)!))
            : Integer(state, SqlExtendedTemporal.EpochNanoseconds(value is DateTime ? SqlSessionZone.Civil(value) : value));
    }

    /// <summary>Hashes text by its UTF-16 code units.</summary>
    /// <param name="kind">Value kind.</param>
    /// <param name="text">Text.</param>
    /// <returns>Hash.</returns>
    private static ulong Text(Kind kind, string text)
    {
        var state = Combine(Tag(kind), (ulong)text.Length);
        foreach (var unit in text)
        {
            state = Combine(state, unit);
        }

        return state;
    }

    /// <summary>Hashes bytes in order.</summary>
    /// <param name="kind">Value kind.</param>
    /// <param name="bytes">Content.</param>
    /// <returns>Hash.</returns>
    private static ulong Bytes(Kind kind, ReadOnlySpan<byte> bytes)
    {
        var state = Combine(Tag(kind), (ulong)bytes.Length);
        foreach (var item in bytes)
        {
            state = Combine(state, item);
        }

        return state;
    }

    /// <summary>Hashes list elements in order.</summary>
    /// <param name="list">Elements.</param>
    /// <param name="depth">Nesting depth.</param>
    /// <returns>Hash.</returns>
    private static ulong List(IList list, int depth)
    {
        var state = Combine(Tag(Kind.List), (ulong)list.Count);
        foreach (var item in list)
        {
            state = Combine(state, Of(item, depth));
        }

        return state;
    }

    /// <summary>Hashes tuple fields in order.</summary>
    /// <param name="tuple">Fields.</param>
    /// <param name="depth">Nesting depth.</param>
    /// <returns>Hash.</returns>
    private static ulong Tuple(SqlTuple tuple, int depth)
    {
        var state = Combine(Tag(Kind.Tuple), (ulong)tuple.Count);
        for (var index = 0; index < tuple.Count; index++)
        {
            state = Combine(state, Of(tuple[index], depth));
        }

        return state;
    }

    /// <summary>Hashes map entries in order.</summary>
    /// <param name="map">Entries.</param>
    /// <param name="depth">Nesting depth.</param>
    /// <returns>Hash.</returns>
    private static ulong Map(SqlMap map, int depth)
    {
        var state = Combine(Tag(Kind.Map), (ulong)map.Count);
        for (var index = 0; index < map.Count; index++)
        {
            var entry = map[index];
            state = Combine(Combine(state, Of(entry.Key, depth)), Of(entry.Value, depth));
        }

        return state;
    }

    /// <summary>Hashes named fields. Names ignore case and their order has no effect.</summary>
    /// <param name="record">Fields.</param>
    /// <param name="depth">Nesting depth.</param>
    /// <returns>Hash.</returns>
    private static ulong Record(IReadOnlyDictionary<string, object?> record, int depth)
    {
        var fields = 0UL;
        foreach (var field in record)
        {
            fields = unchecked(fields + Combine(Text(Kind.Text, field.Key.ToUpperInvariant()), Of(field.Value, depth)));
        }

        return Combine(Combine(Tag(Kind.Record), (ulong)record.Count), fields);
    }

    /// <summary>Starts a hash for a kind of value.</summary>
    /// <param name="kind">Value kind.</param>
    /// <returns>Initial state.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static ulong Tag(Kind kind) => (ulong)kind;

    /// <summary>Adds a word to a hash.</summary>
    /// <param name="state">Previous state.</param>
    /// <param name="word">Next word.</param>
    /// <returns>Next state.</returns>
    private static ulong Combine(ulong state, ulong word)
    {
        const ulong increment = 0x9E3779B97F4A7C15UL;
        const ulong factor = 0xFF51AFD7ED558CCDUL;
        return SqlSampleRandom.Mix(unchecked((state * factor) + word + increment));
    }
}
