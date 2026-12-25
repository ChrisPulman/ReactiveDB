// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections;
using System.Collections.Frozen;
using System.Globalization;
using System.Numerics;

namespace ReactiveDB.UI.Data.Schema;

/// <summary>Writes values for the ReactiveDB engine so that comparisons keep their type and can use an index.</summary>
internal static class NativeLiteral
{
    /// <summary>Digits that a number can have without a type.</summary>
    private const int MaximumDigits = 38;

    /// <summary>Missing value.</summary>
    private const string Null = "NULL";

    /// <summary>Type that holds values of any type.</summary>
    private const string Any = "VARIANT";

    /// <summary>Map type.</summary>
    private const string MapType = "MAP";

    /// <summary>Tuple type.</summary>
    private const string TupleType = "TUPLE";

    /// <summary>Large approximate number.</summary>
    private const string Double = "DOUBLE";

    /// <summary>Small approximate number.</summary>
    private const string Float = "FLOAT";

    /// <summary>Large whole number.</summary>
    private const string Huge = "HUGEINT";

    /// <summary>Types of whole numbers that compare with any number.</summary>
    private static readonly FrozenSet<string> WholeTypes = FrozenSet.Create(StringComparer.Ordinal, ["TINYINT", "SMALLINT", "INTEGER", "BIGINT", Huge]);

    /// <summary>Writers by value type.</summary>
    private static readonly FrozenDictionary<Type, Func<object, SqlLogicalType?, string>> Writers = CreateWriters();

    /// <summary>Writes a value.</summary>
    /// <param name="value">CLR or engine value, or null.</param>
    /// <param name="type">Declared column type, or null.</param>
    /// <returns>The SQL literal.</returns>
    /// <exception cref="ArgumentException">The value has no SQL form.</exception>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static string Format(object? value, string? type) => Write(value, NativeTypes.TryParse(type));

    /// <summary>Creates the writers.</summary>
    /// <returns>Writers by value type.</returns>
    private static FrozenDictionary<Type, Func<object, SqlLogicalType?, string>> CreateWriters()
    {
        var result = new Dictionary<Type, Func<object, SqlLogicalType?, string>>
        {
            [typeof(DBNull)] = static (_, _) => Null,
            [typeof(Variant)] = static (value, _) => $"CAST({Write(((Variant)value).Value, null)} AS {Any})",
            [typeof(string)] = static (value, type) => Text((string)value, type),
            [typeof(char)] = static (value, type) => Text(value.ToString()!, type),
            [typeof(bool)] = static (value, _) => (bool)value ? "TRUE" : "FALSE",
            [typeof(Guid)] = static (value, _) => $"UUID '{value}'",
            [typeof(byte[])] = static (value, _) => Binary((byte[])value),
            [typeof(ReadOnlyMemory<byte>)] = static (value, _) => Binary(((ReadOnlyMemory<byte>)value).Span),
            [typeof(Blob)] = static (value, _) => Binary(((Blob)value).Bytes),
            [typeof(BitString)] = static (value, _) => $"CAST('{value}' AS BIT)",
        };
        AddAll(result, Whole, [typeof(sbyte), typeof(byte), typeof(short), typeof(ushort), typeof(int), typeof(uint), typeof(long), typeof(ulong)]);
        AddAll(result, Whole, [typeof(Int128), typeof(UInt128), typeof(BigInteger)]);
        AddAll(result, Exact, [typeof(decimal), typeof(ExactDecimal), typeof(AvroDecimal), typeof(OrcDecimal)]);
        AddAll(result, Real, [typeof(double), typeof(float), typeof(Half)]);
        foreach (var (type, writer) in NativeTimeLiteral.Writers)
        {
            result.Add(type, writer);
        }

        return result.ToFrozenDictionary();
    }

    /// <summary>Uses one writer for several value types.</summary>
    /// <param name="writers">Writers by value type.</param>
    /// <param name="writer">Writer.</param>
    /// <param name="types">Value types.</param>
    private static void AddAll(Dictionary<Type, Func<object, SqlLogicalType?, string>> writers, Func<object, SqlLogicalType?, string> writer, ReadOnlySpan<Type> types)
    {
        foreach (var type in types)
        {
            writers.Add(type, writer);
        }
    }

    /// <summary>Writes a value.</summary>
    /// <param name="value">Value, or null.</param>
    /// <param name="type">Type, or null when unknown.</param>
    /// <returns>The SQL literal.</returns>
    private static string Write(object? value, SqlLogicalType? type)
    {
        if (value is null)
        {
            return Null;
        }

        if (type is { BaseName: Any } && value is not Variant)
        {
            return $"CAST({Write(value, null)} AS {Any})";
        }

        return Writers.TryGetValue(value.GetType(), out var writer) ? writer(value, type) : Nested(value, type);
    }

    /// <summary>Writes a list, structure, map or extended date.</summary>
    /// <param name="value">Value without its own writer.</param>
    /// <param name="type">Type, or null when unknown.</param>
    /// <returns>The SQL literal.</returns>
    /// <exception cref="ArgumentException">The value has no SQL form.</exception>
    private static string Nested(object value, SqlLogicalType? type) => value switch
    {
        IEnumerable<KeyValuePair<object, object?>> map => Map(map, type),
        IEnumerable<KeyValuePair<string, object?>> map when type is { BaseName: MapType } => Map(map, type),
        IEnumerable<KeyValuePair<string, object?>> fields => Structure(fields, type),
        IEnumerable items => List(items, type),
        _ when type is not null && NativeTimeLiteral.IsTemporal(type.BaseName) => NativeTimeLiteral.Typed(type.BaseName, value.ToString()!),
        _ => throw new ArgumentException("This value has no SQL form."),
    };

    /// <summary>Writes text, converted when the column holds another type.</summary>
    /// <param name="text">Text.</param>
    /// <param name="type">Column type, or null.</param>
    /// <returns>The SQL literal.</returns>
    /// <exception cref="ArgumentException">The column holds binary values.</exception>
    private static string Text(string text, SqlLogicalType? type)
    {
        var name = type?.BaseName;
        if (name is null or NativeTypes.Text or "JSON")
        {
            return SqlName.Literal(text);
        }

        Require.That(name is not "BLOB", "Text cannot be compared with binary values.");
        if (name is "UUID" || NativeTimeLiteral.IsTemporal(name))
        {
            return NativeTimeLiteral.Typed(name, text);
        }

        const NumberStyles style = NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint;
        var isNumber = IsExact(name) && decimal.TryParse(text, style, CultureInfo.InvariantCulture, out _);
        return isNumber ? Exact(text, type) : $"CAST({SqlName.Literal(text)} AS {type!.Name})";
    }

    /// <summary>Reports whether a type holds exact numbers.</summary>
    /// <param name="type">Type name, or null.</param>
    /// <returns>Whether approximate numbers are written without an exponent for it.</returns>
    private static bool IsExact(string? type) => type is "DECIMAL" || (type is not null && WholeTypes.Contains(type));

    /// <summary>Writes a whole number.</summary>
    /// <param name="value">Number.</param>
    /// <param name="type">Column type, or null.</param>
    /// <returns>The SQL literal.</returns>
    private static string Whole(object value, SqlLogicalType? type)
    {
        var text = ((IFormattable)value).ToString(null, CultureInfo.InvariantCulture);
        if (type is { BaseName: Double or Float })
        {
            return Real(double.Parse(text, CultureInfo.InvariantCulture), type);
        }

        return text.AsSpan().TrimStart('-').Length > MaximumDigits ? $"CAST('{text}' AS {WideType(value, type)})" : text;
    }

    /// <summary>Selects the type of a number that is too long to stand alone.</summary>
    /// <param name="value">Number.</param>
    /// <param name="type">Column type, or null.</param>
    /// <returns>The type name.</returns>
    private static string WideType(object value, SqlLogicalType? type) => value switch
    {
        _ when type is { BaseName: Huge or "UHUGEINT" or "BIGNUM" } => type.BaseName,
        Int128 => Huge,
        UInt128 => "UHUGEINT",
        _ => "BIGNUM",
    };

    /// <summary>Writes an exact number.</summary>
    /// <param name="value">Number.</param>
    /// <param name="type">Column type, or null.</param>
    /// <returns>The SQL literal.</returns>
    private static string Exact(object value, SqlLogicalType? type)
    {
        var text = value is IFormattable number ? number.ToString(null, CultureInfo.InvariantCulture) : value.ToString()!;
        if (type is { BaseName: Double or Float })
        {
            return Real(double.Parse(text, CultureInfo.InvariantCulture), type);
        }

        // An index on whole numbers is not used when the value has decimals.
        var isWhole = type is not null && WholeTypes.Contains(type.BaseName) && text.Contains('.', StringComparison.Ordinal);
        return isWhole ? text.TrimEnd('0').TrimEnd('.') : text;
    }

    /// <summary>Writes an approximate number. The exponent keeps it from being read as an exact one.</summary>
    /// <param name="value">Number.</param>
    /// <param name="type">Column type, or null.</param>
    /// <returns>The SQL literal.</returns>
    private static string Real(object value, SqlLogicalType? type)
    {
        var name = type?.BaseName;
        var number = Number(value);
        var isFloat = name is Float || (name is not Double && value is not double);
        if (!double.IsFinite(number))
        {
            return $"CAST('{Special(number)}' AS {(isFloat ? Float : Double)})";
        }

        if (IsExact(name) && Math.Abs(number) < (double)decimal.MaxValue)
        {
            return Exact((decimal)number, type);
        }

        if (isFloat)
        {
            return $"CAST('{((float)number).ToString("R", CultureInfo.InvariantCulture)}' AS {Float})";
        }

        var digits = number.ToString("R", CultureInfo.InvariantCulture);
        return digits.Contains('E', StringComparison.Ordinal) ? digits : $"{digits}E0";
    }

    /// <summary>Widens an approximate number.</summary>
    /// <param name="value">Number.</param>
    /// <returns>The same number as a double.</returns>
    private static double Number(object value) => value switch
    {
        Half half => (double)half,
        float small => small,
        _ => (double)value,
    };

    /// <summary>Names a number that has no digits.</summary>
    /// <param name="number">Infinity or not a number.</param>
    /// <returns>The name that the engine reads.</returns>
    private static string Special(double number) => number switch
    {
        double.PositiveInfinity => "Infinity",
        double.NegativeInfinity => "-Infinity",
        _ => "NaN",
    };

    /// <summary>Writes bytes.</summary>
    /// <param name="bytes">Bytes.</param>
    /// <returns>The SQL literal.</returns>
    private static string Binary(ReadOnlySpan<byte> bytes) => $"unhex('{Convert.ToHexString(bytes)}')";

    /// <summary>Writes a list or tuple. An empty list needs its type.</summary>
    /// <param name="items">Items.</param>
    /// <param name="type">Type, or null.</param>
    /// <returns>The SQL expression.</returns>
    private static string List(IEnumerable items, SqlLogicalType? type)
    {
        var parts = new List<string>();
        foreach (var item in items)
        {
            parts.Add(Write(item, Child(type, parts.Count)));
        }

        var text = string.Join(SqlList.Comma, parts);
        if (type is { BaseName: TupleType })
        {
            return $"row({text})";
        }

        return parts.Count == 0 && type is not null ? $"CAST([] AS {type.Name})" : $"[{text}]";
    }

    /// <summary>Selects the type of a list or tuple item.</summary>
    /// <param name="type">Type, or null.</param>
    /// <param name="index">Item position.</param>
    /// <returns>The item type, or null.</returns>
    private static SqlLogicalType? Child(SqlLogicalType? type, int index) => type switch
    {
        { BaseName: "LIST" or "ARRAY" } => type.Children[0],
        { BaseName: TupleType } when index < type.Children.Count => type.Children[index],
        _ => null,
    };

    /// <summary>Writes a structure.</summary>
    /// <param name="fields">Fields.</param>
    /// <param name="type">Type, or null.</param>
    /// <returns>The SQL expression.</returns>
    private static string Structure(IEnumerable<KeyValuePair<string, object?>> fields, SqlLogicalType? type)
    {
        var parts = new List<string>();
        foreach (var (name, value) in fields)
        {
            var index = type is null ? -1 : SqlList.IndexOf(type.FieldNames, name, StringComparer.OrdinalIgnoreCase);
            parts.Add($"{SqlName.Literal(name)}: {Write(value, index < 0 ? null : type!.Children[index])}");
        }

        return $"{{{string.Join(SqlList.Comma, parts)}}}";
    }

    /// <summary>Writes a map.</summary>
    /// <typeparam name="TKey">Key type.</typeparam>
    /// <param name="entries">Entries.</param>
    /// <param name="type">Type, or null.</param>
    /// <returns>The SQL expression.</returns>
    private static string Map<TKey>(IEnumerable<KeyValuePair<TKey, object?>> entries, SqlLogicalType? type)
    {
        var (keys, values) = type is { BaseName: MapType } ? (type.Children[0], type.Children[1]) : (null, null);
        var parts = new List<string>();
        foreach (var (key, value) in entries)
        {
            parts.Add($"{Write(key, keys)}: {Write(value, values)}");
        }

        return $"MAP {{{string.Join(SqlList.Comma, parts)}}}";
    }
}
