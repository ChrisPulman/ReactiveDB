// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Numerics;

namespace ReactiveDB;

/// <summary>Reconciles known scalar domains before combining rows.</summary>
internal static class SqlSetType
{
    /// <summary>Distinguishes untyped text from an explicitly declared character value.</summary>
    internal const string TextLiteral = "STRING_LITERAL";

    /// <summary>Bits per byte.</summary>
    private const int BitsPerByte = 8;

    /// <summary>Arbitrary precision integer name.</summary>
    private const string BigName = "BIGNUM";

    /// <summary>Double precision declaration.</summary>
    private const string DoubleName = "DOUBLE";

    /// <summary>Single precision declaration.</summary>
    private const string RealName = "REAL";

    /// <summary>Fixed point radix in catalog declarations.</summary>
    private const int DecimalRadix = 10;

    /// <summary>Scalar precedence with a shared slot for numbers.</summary>
    private static readonly string[] Precedence = ["BOOLEAN", "NUMERIC", "TIME", "DATE", "TIMESTAMP", "INTERVAL", "VARCHAR", "BLOB", "UUID"];

    /// <summary>Signed types ordered by increasing register width.</summary>
    private static readonly string[] Signed = ["TINYINT", "SMALLINT", "INTEGER", "BIGINT", "HUGEINT"];

    /// <summary>Unsigned types ordered by increasing register width.</summary>
    private static readonly string[] Unsigned = ["UTINYINT", "USMALLINT", "UINTEGER", "UBIGINT", "UHUGEINT"];

    /// <summary>Integral decimal digits for signed widths.</summary>
    private static readonly int[] Digits = [3, 5, 10, 19, 39];

    /// <summary>Merges children with the set operation rule.</summary>
    private static readonly Func<string, string, string?> CommonChild = Common;

    /// <summary>Merges children only when neither conversion can fail.</summary>
    private static readonly Func<string, string, string?> WidenChild = Widen;

    /// <summary>Finds the shared declaration of two bound columns.</summary>
    /// <param name="left">Left declaration or unknown.</param>
    /// <param name="right">Right declaration or unknown.</param>
    /// <returns>Common declaration, if known.</returns>
    internal static string? Common(string? left, string? right)
    {
        if (left is null || right is null)
        {
            return null;
        }

        if (left == "NULL")
        {
            return right;
        }

        if (right == "NULL" || left == right)
        {
            return left;
        }

        return left.EndsWith(']') || right.EndsWith(']') ? Nested(left, right) : Fields(left, right);
    }

    /// <summary>Returns a prebound conversion for one changed column.</summary>
    /// <param name="target">Common target declaration.</param>
    /// <returns>Conversion to the shared representation.</returns>
    internal static Func<object, object?> Converter(string target)
    {
        if (target.EndsWith(']') || SqlSetMap.IsMap(target) || SqlSetStruct.IsUnion(target))
        {
            return new SqlColumn($"item {SqlOrigin.Resolve(target)}", [], [], 0, true).ConvertValue;
        }

        var type = SqlTypeInfo.Describe(target);
        if (type.Radix is null)
        {
            var cast = SqlCast.Resolve(target);
            return value => cast(value) ?? throw new FormatException($"Cannot convert set value to {target}.");
        }

        return type.Radix == DecimalRadix ? SqlCast.FixedPoint(type.Precision!.Value, type.Scale!.Value) : SqlCast.Resolve(target);
    }

    /// <summary>Combines known declarations using implicit conditional conversions.</summary>
    /// <param name="left">Current result declaration.</param>
    /// <param name="right">Next result declaration.</param>
    /// <returns>Common result type.</returns>
    /// <exception cref="FormatException">An explicit cast is required.</exception>
    internal static string Implicit(string left, string right)
    {
        if (left == right || right == "NULL")
        {
            return left;
        }

        if (left is "NULL" or TextLiteral)
        {
            return right;
        }

        if (right == TextLiteral)
        {
            return left;
        }

        var common = SqlSetType.Common(left, right);
        if (common is null || !Compatible(left, right))
        {
            throw new FormatException($"Expressions of type {left} and {right} require an explicit cast.");
        }

        return common;
    }

    /// <summary>Finds a common type only when converting either input cannot fail.</summary>
    /// <param name="left">First declaration.</param>
    /// <param name="right">Second declaration.</param>
    /// <returns>Shared declaration, or null when no single type holds every value of both.</returns>
    internal static string? Widen(string left, string right)
    {
        if (right == "NULL" || left.Equals(right, StringComparison.OrdinalIgnoreCase))
        {
            return left;
        }

        if (left == "NULL")
        {
            return right;
        }

        return left.EndsWith(']') || right.EndsWith(']') ? WidenList(left, right) : WidenFields(left, right);
    }

    /// <summary>Widens the children of matching composite types.</summary>
    /// <param name="left">First declaration without list dimensions.</param>
    /// <param name="right">Second declaration without list dimensions.</param>
    /// <returns>Shared declaration or null.</returns>
    private static string? WidenFields(string left, string right)
    {
        if (Both(SqlSetStruct.IsStruct) || Both(SqlSetStruct.IsUnion))
        {
            return SqlSetStruct.Common(left, right, WidenChild);
        }

        return Both(SqlSetMap.IsMap) ? SqlSetMap.Common(left, right, WidenChild) : WidenScalar(left, right);

        bool Both(Func<string, bool> family) => family(left) && family(right);
    }

    /// <summary>Widens list elements and drops a fixed length that differs.</summary>
    /// <param name="left">First declaration.</param>
    /// <param name="right">Second declaration.</param>
    /// <returns>Shared list, or null for a scalar or incompatible elements.</returns>
    private static string? WidenList(string left, string right)
    {
        if (!left.EndsWith(']') || !right.EndsWith(']'))
        {
            return null;
        }

        var first = left.LastIndexOf('[');
        var second = right.LastIndexOf('[');
        if (Widen(left[..first], right[..second]) is not { } element)
        {
            return null;
        }

        return left.AsSpan(first).SequenceEqual(right.AsSpan(second)) ? string.Concat(element, left.AsSpan(first)) : $"{element}[]";
    }

    /// <summary>Rejects unrelated families and decimals without room for every whole digit.</summary>
    /// <param name="left">First scalar.</param>
    /// <param name="right">Second scalar.</param>
    /// <returns>Shared scalar or null.</returns>
    private static string? WidenScalar(string left, string right)
    {
        if (Fields(left, right) is not { } common || !Compatible(left, right))
        {
            return null;
        }

        var target = SqlTypeInfo.Describe(common);
        return target.Radix != DecimalRadix || (Fits(SqlTypeInfo.Describe(left), target) && Fits(SqlTypeInfo.Describe(right), target)) ? common : null;

        static bool Fits(in SqlTypeInfo source, in SqlTypeInfo target) =>
            source.Name != BigName && (source.Radix is null ? 1 : Whole(source)) <= Whole(target);
    }

    /// <summary>Checks compatible families after common type resolution.</summary>
    /// <param name="left">First typed value.</param>
    /// <param name="right">Second typed value.</param>
    /// <returns>Whether implicit promotion is permitted.</returns>
    private static bool Compatible(string left, string right)
    {
        if (left.EndsWith(']') || SqlSetStruct.IsStruct(left) || SqlSetMap.IsMap(left) || SqlSetStruct.IsUnion(left))
        {
            return true;
        }

        var a = SqlTypeInfo.Describe(left);
        var b = SqlTypeInfo.Describe(right);
        return a.Name == b.Name || (Numeric(a) && Numeric(b)) || (Temporal(a) && Temporal(b));

        static bool Numeric(in SqlTypeInfo type) => type.Radix is not null || type.Name == "BOOLEAN";

        static bool Temporal(in SqlTypeInfo type) => type.Name is "DATE" or "TIMESTAMP";
    }

    /// <summary>Combines scalar or named record fields after resolving collection dimensions.</summary>
    /// <param name="left">First declaration.</param>
    /// <param name="right">Second declaration.</param>
    /// <returns>Shared type when known.</returns>
    private static string? Fields(string left, string right)
    {
        var tagged = SqlSetStruct.IsUnion(left);
        if (tagged != SqlSetStruct.IsUnion(right))
        {
            return null;
        }

        if (tagged || (SqlSetStruct.IsStruct(left) && SqlSetStruct.IsStruct(right)))
        {
            return SqlSetStruct.Common(left, right, CommonChild);
        }

        if (SqlSetMap.IsMap(left) && SqlSetMap.IsMap(right))
        {
            return SqlSetMap.Common(left, right, CommonChild);
        }

        var a = SqlTypeInfo.Describe(SqlOrigin.Resolve(left));
        var b = SqlTypeInfo.Describe(SqlOrigin.Resolve(right));
        return a.Radix is null || b.Radix is null ? Scalar(a, b) : Numeric(a, b);
    }

    /// <summary>Combines element types and retains a fixed dimension when both inputs are arrays.</summary>
    /// <param name="left">First collection declaration.</param>
    /// <param name="right">Second collection declaration.</param>
    /// <returns>Combined collection declaration when the element types are compatible.</returns>
    private static string? Nested(string left, string right)
    {
        if (!left.EndsWith(']') || !right.EndsWith(']'))
        {
            return null;
        }

        var x = left.LastIndexOf('[');
        var y = right.LastIndexOf('[');
        var element = Common(left[..x], right[..y]);
        if (element is null)
        {
            return null;
        }

        var first = left.AsSpan(x);
        var second = right.AsSpan(y);
        if (first.SequenceEqual(second))
        {
            return string.Concat(element, first);
        }

        if (first.SequenceEqual("[]") || second.SequenceEqual("[]"))
        {
            return $"{element}[]";
        }

        var width = Math.Max(int.Parse(first[1..^1], CultureInfo.InvariantCulture), int.Parse(second[1..^1], CultureInfo.InvariantCulture));
        return string.Create(CultureInfo.InvariantCulture, $"{element}[{width}]");
    }

    /// <summary>Chooses the higher priority scalar while leaving incompatible types unresolved.</summary>
    /// <param name="a">First declaration.</param>
    /// <param name="b">Second declaration.</param>
    /// <returns>Shared scalar name or null for unsupported types.</returns>
    private static string? Scalar(in SqlTypeInfo a, in SqlTypeInfo b)
    {
        if (a.Name == "BIT" || b.Name == "BIT")
        {
            return a.Name == b.Name ? "BIT" : null;
        }

        var left = Priority(a);
        var right = Priority(b);
        if (left < 0 || right < 0)
        {
            return null;
        }

        return left > right ? a.Name : b.Name;

        static int Priority(in SqlTypeInfo type) => type.Radix is not null ? 1 : Array.IndexOf(Precedence, type.Name);
    }

    /// <summary>Chooses a floating, decimal or integral result.</summary>
    /// <param name="a">First numeric type.</param>
    /// <param name="b">Second numeric type.</param>
    /// <returns>Common type.</returns>
    private static string Numeric(in SqlTypeInfo a, in SqlTypeInfo b)
    {
        if (a.Name == DoubleName || b.Name == DoubleName)
        {
            return DoubleName;
        }

        if (a.Name == RealName || b.Name == RealName)
        {
            return RealName;
        }

        if (a.Radix == DecimalRadix || b.Radix == DecimalRadix)
        {
            var scale = Math.Max(a.Scale!.Value, b.Scale!.Value);
            var width = Math.Min(SqlCast.MaximumWidth, Math.Max(Whole(a), Whole(b)) + scale);
            return string.Create(CultureInfo.InvariantCulture, $"DECIMAL({width},{scale})");
        }

        return a.Name == BigName || b.Name == BigName ? BigName : Integral(a, b);
    }

    /// <summary>Promotes fixed-width integers without losing an unsigned high bit.</summary>
    /// <param name="a">First operand.</param>
    /// <param name="b">Second operand.</param>
    /// <returns>Common integer type.</returns>
    private static string Integral(in SqlTypeInfo a, in SqlTypeInfo b)
    {
        var x = Rank(a);
        var y = Rank(b);
        var first = a.Name![0] == 'U';
        var second = b.Name![0] == 'U';
        if (first == second)
        {
            return (first ? Unsigned : Signed)[Math.Max(x, y)];
        }

        var rank = first ? Math.Max(x + 1, y) : Math.Max(x, y + 1);
        return rank == Signed.Length ? BigName : Signed[rank];
    }

    /// <summary>Reserves enough digits to the left of the decimal point.</summary>
    /// <param name="type">Fixed point or integral declaration.</param>
    /// <returns>Whole decimal digits.</returns>
    private static int Whole(in SqlTypeInfo type)
    {
        const int unsignedDigits = 20;
        if (type.Name == BigName)
        {
            return SqlCast.MaximumWidth;
        }

        if (type.Radix == DecimalRadix)
        {
            return type.Precision!.Value - type.Scale!.Value;
        }

        return type.Name == "UBIGINT" ? unsignedDigits : Digits[Rank(type)];
    }

    /// <summary>Maps the bit width to the corresponding entry in the integer type tables.</summary>
    /// <param name="type">Integral SQL type.</param>
    /// <returns>Zero-based width index.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static int Rank(in SqlTypeInfo type) => BitOperations.Log2((uint)type.Precision!.Value / BitsPerByte);
}
