// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Maps operand declarations to the carrier that an operator returns.</summary>
internal static class SqlOperatorType
{
    /// <summary>Interval declaration.</summary>
    internal const string Interval = "INTERVAL";

    /// <summary>Binary declaration.</summary>
    internal const string Bytes = "BLOB";

    /// <summary>Calendar day declaration.</summary>
    private const string Date = "DATE";

    /// <summary>Clock declaration.</summary>
    private const string Time = "TIME";

    /// <summary>Microsecond timestamp declaration.</summary>
    private const string Timestamp = "TIMESTAMP";

    /// <summary>Double precision declaration.</summary>
    private const string Real = "DOUBLE";

    /// <summary>Signed 128-bit declaration.</summary>
    private const string Wide = "HUGEINT";

    /// <summary>Unsigned 128-bit declaration.</summary>
    private const string UnsignedWide = "UHUGEINT";

    /// <summary>Unsigned 64-bit declaration.</summary>
    private const string UnsignedLong = "UBIGINT";

    /// <summary>Arbitrary precision integer declaration.</summary>
    private const string Big = "BIGNUM";

    /// <summary>Resolves a binary operator.</summary>
    /// <param name="left">Left declaration.</param>
    /// <param name="right">Right declaration.</param>
    /// <param name="operation">Operator token.</param>
    /// <returns>Result declaration, or null when it depends on row values.</returns>
    internal static string? Resolve(string? left, string? right, string operation)
    {
        if (operation is "&&" or "@>" or "<@")
        {
            return "BOOLEAN";
        }

        if (Name(left) is not { } first || Name(right) is not { } second)
        {
            return null;
        }

        if (first == SqlStaticType.Untyped)
        {
            first = second;
        }

        return first == SqlStaticType.Untyped ? first : Typed(first, second == SqlStaticType.Untyped ? first : second, operation);
    }

    /// <summary>Resolves arithmetic negation.</summary>
    /// <param name="type">Operand declaration.</param>
    /// <returns>Result declaration or null.</returns>
    internal static string? Negated(string? type) => type == Interval ? type : Resolve("INTEGER", type, "-");

    /// <summary>Resolves bitwise complement.</summary>
    /// <param name="type">Operand declaration.</param>
    /// <returns>Result declaration or null.</returns>
    internal static string? Complement(string? type) => Name(type) is { } name && IsBits(name) ? name : null;

    /// <summary>Checks for a type with a calendar day.</summary>
    /// <param name="type">Canonical declaration.</param>
    /// <returns>Whether date fields apply.</returns>
    internal static bool IsCalendar(string? type) => type == Date || type?.StartsWith(Timestamp, StringComparison.Ordinal) == true;

    /// <summary>Normalizes a scalar declaration.</summary>
    /// <param name="type">Declaration or null.</param>
    /// <returns>Canonical name, or null when unknown.</returns>
    internal static string? Name(string? type) => type is null ? null : SqlCast.ScalarName(type) ?? type;

    /// <summary>Checks for a scalar number.</summary>
    /// <param name="type">Canonical declaration.</param>
    /// <returns>Whether arithmetic applies.</returns>
    internal static bool IsNumber(string type) => SqlIntegerMath.KnownInteger(type) || SqlFinite.IsFloating(type) || SqlGetTypeMetadata.IsDecimal(type);

    /// <summary>Resolves concatenation of text, bytes or lists.</summary>
    /// <param name="first">Left declaration.</param>
    /// <param name="second">Right declaration.</param>
    /// <returns>Result declaration, or null for lists of incompatible elements.</returns>
    private static string? Concatenated(string first, string second)
    {
        if (first.EndsWith(']') || second.EndsWith(']'))
        {
            return SqlStaticType.Element(first) is { } left && SqlStaticType.Element(second) is { } right && SqlSetType.Widen(left, right) is { } element ? $"{element}[]" : null;
        }

        return first == Bytes || second == Bytes ? Bytes : "VARCHAR";
    }

    /// <summary>Resolves an operator with two known operand types.</summary>
    /// <param name="first">Left declaration.</param>
    /// <param name="second">Right declaration.</param>
    /// <param name="operation">Operator token.</param>
    /// <returns>Result declaration or null.</returns>
    private static string? Typed(string first, string second, string operation) => operation switch
    {
        "||" => Concatenated(first, second),
        "<<" or ">>" => IsBits(first) ? first : null,
        "&" or "|" or "XOR" => IsBits(first) && IsBits(second) ? SqlSetType.Common(first, second) : null,
        _ => Arithmetic(first, second, operation),
    };

    /// <summary>Checks operands of bitwise operators.</summary>
    /// <param name="type">Canonical declaration.</param>
    /// <returns>Whether bit operations apply.</returns>
    private static bool IsBits(string type) => type == "BIT" || SqlIntegerMath.KnownInteger(type);

    /// <summary>Resolves numeric and calendar arithmetic.</summary>
    /// <param name="first">Left declaration.</param>
    /// <param name="second">Right declaration.</param>
    /// <param name="operation">Operator token.</param>
    /// <returns>Result declaration or null.</returns>
    private static string? Arithmetic(string first, string second, string operation)
    {
        if (first == Interval || second == Interval)
        {
            return Offset(first, second, operation);
        }

        if (IsCalendar(first) || IsCalendar(second) || first == Time)
        {
            return operation is "+" or "-" ? Calendar(first, second, operation == "-") : null;
        }

        return IsNumber(first) && IsNumber(second) ? Numeric(first, second, operation) : null;
    }

    /// <summary>Resolves arithmetic with an interval.</summary>
    /// <param name="first">Left declaration.</param>
    /// <param name="second">Right declaration.</param>
    /// <param name="operation">Operator token.</param>
    /// <returns>Result declaration or null.</returns>
    private static string? Offset(string first, string second, string operation)
    {
        var other = first == Interval ? second : first;
        if (operation is "+" or "-")
        {
            return other == Date ? Timestamp : Shifted(other);
        }

        return IsNumber(other) && operation != "%" ? Interval : null;

        static string? Shifted(string type) => type is Interval or Time || IsCalendar(type) ? type : null;
    }

    /// <summary>Resolves calendar differences and day shifts.</summary>
    /// <param name="first">Left declaration.</param>
    /// <param name="second">Right declaration.</param>
    /// <param name="subtract">Whether operands are subtracted.</param>
    /// <returns>Result declaration or null.</returns>
    private static string? Calendar(string first, string second, bool subtract)
    {
        if (subtract)
        {
            return first == Date && (second == Date || SqlIntegerMath.KnownInteger(second)) ? DayResult(second) : Difference(first, second);
        }

        if (first != Date && second != Date)
        {
            return null;
        }

        var other = first == Date ? second : first;
        return other == Time ? Timestamp : DayResult(other == Date ? string.Empty : other);
    }

    /// <summary>Resolves a day count or a day shift.</summary>
    /// <param name="operand">Operand combined with the day.</param>
    /// <returns>Count for two days, day for an integer, or null.</returns>
    private static string? DayResult(string operand)
    {
        if (operand == Date)
        {
            return "BIGINT";
        }

        return SqlIntegerMath.KnownInteger(operand) ? Date : null;
    }

    /// <summary>Resolves the distance between two instants or clocks.</summary>
    /// <param name="first">Left declaration.</param>
    /// <param name="second">Right declaration.</param>
    /// <returns>Interval, or null for incompatible operands.</returns>
    private static string? Difference(string first, string second) =>
        first == second || (IsCalendar(first) && IsCalendar(second)) ? Interval : null;

    /// <summary>Resolves numeric operators from the widest operand.</summary>
    /// <param name="first">Left declaration.</param>
    /// <param name="second">Right declaration.</param>
    /// <param name="operation">Operator token.</param>
    /// <returns>Result declaration.</returns>
    private static string? Numeric(string first, string second, string operation)
    {
        if (operation == "/" || SqlFinite.IsFloating(first) || SqlFinite.IsFloating(second))
        {
            return Real;
        }

        return SqlGetTypeMetadata.IsDecimal(first) || SqlGetTypeMetadata.IsDecimal(second)
            ? SqlGetTypeMetadata.DecimalResult(first, second, operation)
            : Integral(first, second, operation);
    }

    /// <summary>Resolves integer operators from the widest operand.</summary>
    /// <param name="first">Left declaration.</param>
    /// <param name="second">Right declaration.</param>
    /// <param name="operation">Operator token.</param>
    /// <returns>Result declaration.</returns>
    private static string? Integral(string first, string second, string operation)
    {
        if (Either(Big) || Either(UnsignedWide))
        {
            return first == second ? first : Big;
        }

        if (Either(Wide))
        {
            return Wide;
        }

        if (!Either(UnsignedLong))
        {
            return SqlMath.IntegralType(first, second);
        }

        return operation == "//" ? Real : "DECIMAL(38,0)";

        bool Either(string type) => first == type || second == type;
    }
}
