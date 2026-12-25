// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Frozen;
using System.Numerics;
using ReactiveDB.UI.Data.Editing;

namespace ReactiveDB.UI.Data.Transfer;

/// <summary>The few forms in which typed files store values.</summary>
internal static class StoredFormats
{
    /// <summary>Most digits of an exact number in a file.</summary>
    internal const int MaximumPrecision = 38;

    /// <summary>Most decimals of a column that people declare.</summary>
    internal const int UsualDecimals = 10;

    /// <summary>Decimals that are kept of a type with too many digits.</summary>
    private const int MaximumDecimals = 18;

    /// <summary>Digits of an exact number whose type does not limit them.</summary>
    private const int UsualPrecision = 28;

    /// <summary>Gets unlimited text.</summary>
    internal static ColumnFormat Text { get; } = new(ValueKind.Text, typeof(string));

    /// <summary>Gets double precision numbers.</summary>
    internal static ColumnFormat Real { get; } = new(ValueKind.Real, typeof(double));

    /// <summary>Gets true and false.</summary>
    internal static ColumnFormat Boolean { get; } = new(ValueKind.Boolean, typeof(bool));

    /// <summary>Gets whole numbers of 32 bits.</summary>
    internal static ColumnFormat Integer { get; } = new(ValueKind.Integer, typeof(int)) { Minimum = int.MinValue, Maximum = int.MaxValue };

    /// <summary>Gets whole numbers of 64 bits.</summary>
    internal static ColumnFormat Long { get; } = new(ValueKind.Integer, typeof(long)) { Minimum = long.MinValue, Maximum = long.MaxValue };

    /// <summary>Gets bytes.</summary>
    internal static ColumnFormat Binary { get; } = new(ValueKind.Binary, typeof(byte[]));

    /// <summary>Gets calendar dates.</summary>
    internal static ColumnFormat Date { get; } = new(ValueKind.Date, typeof(DateOnly));

    /// <summary>Gets times of day.</summary>
    internal static ColumnFormat Time { get; } = new(ValueKind.Time, typeof(TimeOnly));

    /// <summary>Gets dates with a time.</summary>
    internal static ColumnFormat Timestamp { get; } = new(ValueKind.Timestamp, typeof(DateTime));

    /// <summary>Gets points in time.</summary>
    internal static ColumnFormat Instant { get; } = new(ValueKind.Instant, typeof(DateTimeOffset));

    /// <summary>Gets UUID values.</summary>
    internal static ColumnFormat Identifier { get; } = new(ValueKind.Identifier, typeof(Guid));

    /// <summary>Gets the forms of values whose type is enough to select one.</summary>
    private static FrozenDictionary<Type, ColumnFormat> Types { get; } = new Dictionary<Type, ColumnFormat>
    {
        [typeof(bool)] = Boolean,
        [typeof(sbyte)] = Integer,
        [typeof(byte)] = Integer,
        [typeof(short)] = Integer,
        [typeof(ushort)] = Integer,
        [typeof(int)] = Integer,
        [typeof(uint)] = Long,
        [typeof(long)] = Long,
        [typeof(ulong)] = Number(UsualPrecision, 0),
        [typeof(Int128)] = Number(UsualPrecision, 0),
        [typeof(BigInteger)] = Number(UsualPrecision, 0),
        [typeof(Half)] = Real,
        [typeof(float)] = Real,
        [typeof(double)] = Real,
        [typeof(byte[])] = Binary,
        [typeof(DateOnly)] = Date,
        [typeof(TimeOnly)] = Time,
        [typeof(TimeSpan)] = Time,
        [typeof(DateTime)] = Timestamp,
        [typeof(DateTimeOffset)] = Instant,
        [typeof(Guid)] = Identifier,
    }.ToFrozenDictionary();

    /// <summary>Creates the form of exact numbers.</summary>
    /// <param name="precision">Largest number of digits.</param>
    /// <param name="scale">Digits after the decimal point.</param>
    /// <returns>Form.</returns>
    internal static ColumnFormat Number(int precision, int scale) => new(ValueKind.Number, typeof(decimal)) { Precision = precision, Scale = scale };

    /// <summary>Creates the form of exact numbers whose type can have more digits than most programs accept. Digits before the separator matter more than many decimals.</summary>
    /// <param name="precision">Digits.</param>
    /// <param name="scale">Decimals.</param>
    /// <returns>Form with at most <see cref="MaximumPrecision"/> digits.</returns>
    internal static ColumnFormat Limited(int precision, int scale) => precision <= MaximumPrecision
        ? Number(precision, Math.Min(scale, precision))
        : Number(MaximumPrecision, Math.Min(scale, Math.Max(MaximumDecimals, MaximumPrecision - (precision - scale))));

    /// <summary>Selects the form of a column of any source.</summary>
    /// <param name="format">Rules of the source.</param>
    /// <returns>Form.</returns>
    internal static ColumnFormat For(ColumnFormat format) => format.Kind switch
    {
        ValueKind.Boolean => Boolean,
        ValueKind.Integer => Whole(format.Minimum, format.Maximum),
        ValueKind.Number when format.Storage == typeof(double) => Real,
        ValueKind.Number when format.Precision == 0 => Number(UsualPrecision, format.Scale),
        ValueKind.Number => Limited(format.Precision, format.Scale),
        ValueKind.Real => Real,
        ValueKind.Binary => Binary,
        ValueKind.Date => Date,
        ValueKind.Time => Time,
        ValueKind.Timestamp => Timestamp,
        ValueKind.Instant => Instant,
        ValueKind.Identifier => Identifier,
        _ => Text,
    };

    /// <summary>Selects the form of a value.</summary>
    /// <param name="value">Value other than null.</param>
    /// <returns>Form.</returns>
    internal static ColumnFormat Of(object value) => RowShape.Normalize(value) switch
    {
        decimal number => Number(UsualPrecision, Digits(number)),
        TimeSpan span when span < TimeSpan.Zero || span >= TimeSpan.FromDays(1) => Text,
        { } known => Types.GetValueOrDefault(known.GetType(), Text),
        _ => Text,
    };

    /// <summary>Finds a form that holds the values of two forms.</summary>
    /// <param name="left">One form.</param>
    /// <param name="right">Another form.</param>
    /// <returns>The narrowest form for both, which is text when nothing else is.</returns>
    internal static ColumnFormat Widen(ColumnFormat left, ColumnFormat right)
    {
        if (left == right)
        {
            return left;
        }

        var isNumeric = IsNumeric(left.Kind) && IsNumeric(right.Kind);
        if (isNumeric)
        {
            return left.Kind is ValueKind.Real || right.Kind is ValueKind.Real ? Real : Exact(left, right);
        }

        return IsDay(left.Kind) && IsDay(right.Kind) ? Timestamp : Text;
    }

    /// <summary>Counts the decimals of a number. Zeros at the end show how many decimals a column has, but calculations add too many of them.</summary>
    /// <param name="number">Number.</param>
    /// <returns>Digits after the decimal point.</returns>
    internal static int Digits(decimal number)
    {
        var scale = (int)number.Scale;
        while (scale > UsualDecimals && decimal.Round(number, scale - 1) == number)
        {
            scale--;
        }

        return scale;
    }

    /// <summary>Recognizes dates with and without a time.</summary>
    /// <param name="kind">Kind.</param>
    /// <returns>Whether it holds dates.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static bool IsDay(ValueKind kind) => kind is ValueKind.Date or ValueKind.Timestamp;

    /// <summary>Recognizes numbers.</summary>
    /// <param name="kind">Kind.</param>
    /// <returns>Whether it holds numbers.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static bool IsNumeric(ValueKind kind) => kind is ValueKind.Integer or ValueKind.Number or ValueKind.Real;

    /// <summary>Selects the form of whole numbers.</summary>
    /// <param name="minimum">Smallest number.</param>
    /// <param name="maximum">Largest number.</param>
    /// <returns>Form.</returns>
    private static ColumnFormat Whole(BigInteger minimum, BigInteger maximum)
    {
        var wide = minimum >= long.MinValue && maximum <= long.MaxValue ? Long : Number(UsualPrecision, 0);
        return minimum >= int.MinValue && maximum <= int.MaxValue ? Integer : wide;
    }

    /// <summary>Combines exact numbers.</summary>
    /// <param name="left">One form.</param>
    /// <param name="right">Another form.</param>
    /// <returns>Form for both.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static ColumnFormat Exact(ColumnFormat left, ColumnFormat right) => left.Kind is ValueKind.Integer && right.Kind is ValueKind.Integer
        ? Long
        : Number(Math.Max(UsualPrecision, Math.Max(left.Precision, right.Precision)), Math.Max(left.Scale, right.Scale));
}
