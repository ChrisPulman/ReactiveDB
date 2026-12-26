// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Frozen;

namespace ReactiveDB;

/// <summary>Null-propagating unary scalar operations.</summary>
internal static class SqlUnaryFunctions
{
    /// <summary>Null-propagating single-argument functions.</summary>
    internal static readonly FrozenDictionary<string, Func<object, object>> Unary = new Dictionary<string, Func<object, object>>(StringComparer.Ordinal)
    {
        ["ABS"] = Absolute,
        ["UUID_EXTRACT_VERSION"] = SqlUuid.Version,
        ["IS_HISTOGRAM_OTHER_BIN"] = SqlOtherBin.IsOther,
        ["SINH"] = static value => Math.Sinh(SqlTrigonometry.Number(value)),
        ["COSH"] = static value => Math.Cosh(SqlTrigonometry.Number(value)),
        ["TANH"] = static value => Math.Tanh(SqlTrigonometry.Number(value)),
        ["ASINH"] = static value => Math.Asinh(SqlTrigonometry.Number(value)),
        ["ACOSH"] = static value => Math.Acosh(SqlTrigonometry.Number(value)),
        ["ATANH"] = static value => Math.Atanh(SqlTrigonometry.Domain(value)),
        ["SIN"] = static value => Math.Sin(SqlTrigonometry.Number(value)),
        ["COS"] = static value => Math.Cos(SqlTrigonometry.Number(value)),
        ["TAN"] = static value => Math.Tan(SqlTrigonometry.Number(value)),
        ["COT"] = static value => 1 / Math.Tan(SqlTrigonometry.Number(value)),
        ["ATAN"] = static value => Math.Atan(SqlTrigonometry.Number(value)),
        ["ASIN"] = static value => Math.Asin(SqlTrigonometry.Domain(value)),
        ["ACOS"] = static value => Math.Acos(SqlTrigonometry.Domain(value)),
        ["DEGREES"] = SqlTrigonometry.Degrees,
        ["RADIANS"] = SqlTrigonometry.Radians,
        ["ISFINITE"] = SqlFinite.Finite,
        ["ISINF"] = SqlFinite.Infinite,
        ["ISNAN"] = SqlFinite.NaN,
        ["SIGNBIT"] = SqlFinite.SignBit,
        ["JULIAN"] = SqlEpoch.Julian,
        ["CEIL"] = SqlDirectional.Ceiling,
        ["CEILING"] = SqlDirectional.Ceiling,
        ["FLOOR"] = SqlDirectional.Floor,
        ["EVEN"] = SqlDirectional.Even,
        ["SIGN"] = SqlDirectional.Sign,
        ["BIT_COUNT"] = SqlBitCount.Count,
        ["DAYNAME"] = SqlCalendarLabels.DayName,
        ["MONTHNAME"] = SqlCalendarLabels.MonthName,
        ["LAST_DAY"] = static value => SqlCalendarLabels.LastDay(value),
        ["DAYS_IN_MONTH"] = static value => SqlCalendarLabels.DaysInMonth(value),
        ["UPPER"] = static value => SqlMath.Text(value)!.ToUpperInvariant(),
        ["UCASE"] = static value => SqlMath.Text(value)!.ToUpperInvariant(),
        ["LOWER"] = static value => SqlMath.Text(value)!.ToLowerInvariant(),
        ["SQLITE_TRIM"] = static value => SqlMath.Text(value)!.Trim(' '),
        ["SQLITE_LTRIM"] = static value => SqlMath.Text(value)!.TrimStart(' '),
        ["SQLITE_RTRIM"] = static value => SqlMath.Text(value)!.TrimEnd(' '),
        ["SQLITE_LOWER"] = static value => SqliteGeneratedFunctions.AsciiCase(SqlMath.Text(value)!, false),
        ["SQLITE_UPPER"] = static value => SqliteGeneratedFunctions.AsciiCase(SqlMath.Text(value)!, true),
        ["LCASE"] = static value => SqlMath.Text(value)!.ToLowerInvariant(),
        ["LENGTH"] = static value => LengthValue(value),
        ["CHAR_LENGTH"] = static value => LengthValue(value),
        ["CHARACTER_LENGTH"] = static value => LengthValue(value),
        ["LEN"] = static value => LengthValue(value),
        ["STRLEN"] = static value => SqlByteLength.Text(value),
        ["BIT_LENGTH"] = SqlByteLength.Bits,
    }.ToFrozenDictionary(StringComparer.Ordinal);

    /// <summary>Returns a magnitude in the argument's numeric type.</summary>
    /// <param name="value">Input number.</param>
    /// <returns>Absolute value.</returns>
    private static object Absolute(object value) => value switch
    {
        ulong or UInt128 => value,
        System.Numerics.BigInteger integer => System.Numerics.BigInteger.Abs(integer),
        Int128 number => Int128.Abs(number),
        float number => (object)MathF.Abs(number),
        int number => (object)Math.Abs(number),
        long number => Math.Abs(number),
        decimal number => Math.Abs(number),
        ExactDecimal number => new ExactDecimal(Int128.Abs(number.Coefficient), number.Scale),
        _ => Math.Abs(Convert.ToDouble(value, System.Globalization.CultureInfo.InvariantCulture)),
    };

    /// <summary>Counts elements or Unicode scalar values.</summary>
    /// <param name="value">List or text value.</param>
    /// <returns>Length as a 64-bit integer.</returns>
    /// <exception cref="FormatException">Binary values have no character length.</exception>
    private static long LengthValue(object value) => value switch
    {
        BitString bits => bits.Length,
        byte[] or Blob => throw new FormatException("Expected text or a list."),
        System.Collections.IList list => (long)list.Count,
        _ => SqlText.Length(SqlMath.Text(value)!),
    };
}
