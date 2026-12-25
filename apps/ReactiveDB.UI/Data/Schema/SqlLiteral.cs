// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Frozen;
using System.Globalization;
using System.Numerics;

namespace ReactiveDB.UI.Data.Schema;

/// <summary>Writes values for relational sources.</summary>
internal static class SqlLiteral
{
    /// <summary>Missing value.</summary>
    private const string Null = "NULL";

    /// <summary>Writers by value type.</summary>
    private static readonly FrozenDictionary<Type, Func<LiteralSyntax, object, string?, string>> Writers = CreateWriters();

    /// <summary>Writes a value.</summary>
    /// <param name="syntax">Source syntax.</param>
    /// <param name="value">CLR or engine value, or null.</param>
    /// <param name="type">Declared column type, or null.</param>
    /// <returns>The SQL literal.</returns>
    /// <exception cref="ArgumentException">The source cannot hold the value.</exception>
    internal static string Write(LiteralSyntax syntax, object? value, string? type)
    {
        if (value is null)
        {
            return Null;
        }

        return Writers.TryGetValue(value.GetType(), out var writer)
            ? writer(syntax, value, type)
            : syntax.Other(value, type) ?? throw new ArgumentException("This value has no SQL form in this source.");
    }

    /// <summary>Formats a value without regional settings.</summary>
    /// <param name="value">Value.</param>
    /// <param name="format">Format, or null.</param>
    /// <returns>The text.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static string Text(IFormattable value, string? format) => value.ToString(format, CultureInfo.InvariantCulture);

    /// <summary>Creates the writers.</summary>
    /// <returns>Writers by value type.</returns>
    private static FrozenDictionary<Type, Func<LiteralSyntax, object, string?, string>> CreateWriters()
    {
        var result = new Dictionary<Type, Func<LiteralSyntax, object, string?, string>>
        {
            [typeof(DBNull)] = static (_, _, _) => Null,
            [typeof(Variant)] = static (syntax, value, type) => Write(syntax, ((Variant)value).Value, type),
            [typeof(string)] = static (syntax, value, type) => syntax.Text((string)value, type),
            [typeof(bool)] = static (syntax, value, type) => syntax.Boolean((bool)value, type),
            [typeof(Guid)] = static (syntax, value, type) => syntax.Identifier((Guid)value, type),
            [typeof(byte[])] = static (syntax, value, type) => syntax.Binary(Convert.ToHexString((byte[])value), type),
            [typeof(ReadOnlyMemory<byte>)] = static (syntax, value, type) => syntax.Binary(Convert.ToHexString(((ReadOnlyMemory<byte>)value).Span), type),
            [typeof(Blob)] = static (syntax, value, type) => syntax.Binary(Convert.ToHexString(((Blob)value).Bytes), type),
            [typeof(double)] = static (syntax, value, type) => syntax.Real((double)value, Text((double)value, "R"), type),
            [typeof(float)] = static (syntax, value, type) => syntax.Real((float)value, Text((float)value, "R"), type),
            [typeof(Half)] = static (syntax, value, type) => syntax.Real((double)(Half)value, Text((Half)value, "R"), type),
            [typeof(DateOnly)] = static (syntax, value, type) => syntax.Date((DateOnly)value, type),
            [typeof(TimeOnly)] = static (syntax, value, type) => syntax.Time((TimeOnly)value, type),
            [typeof(DateTime)] = static (syntax, value, type) => syntax.Timestamp((DateTime)value, type),
            [typeof(DateTimeOffset)] = static (syntax, value, type) => syntax.Instant((DateTimeOffset)value, type),
            [typeof(TimeSpan)] = static (syntax, value, type) => syntax.Duration((TimeSpan)value, type),
        };
        foreach (var type in (Type[])[typeof(sbyte), typeof(byte), typeof(short), typeof(ushort), typeof(int), typeof(uint), typeof(long), typeof(ulong)])
        {
            result.Add(type, WriteExact);
        }

        foreach (var type in (Type[])[typeof(Int128), typeof(UInt128), typeof(BigInteger), typeof(decimal), typeof(ExactDecimal), typeof(AvroDecimal), typeof(OrcDecimal)])
        {
            result.Add(type, WriteExact);
        }

        foreach (var type in (Type[])[typeof(char), typeof(Interval), typeof(TimeWithOffset), typeof(NanosecondTimestamp), typeof(BitString)])
        {
            result.Add(type, static (syntax, value, column) => syntax.Text(value.ToString()!, column));
        }

        return result.ToFrozenDictionary();
    }

    /// <summary>Writes an exact number.</summary>
    /// <param name="syntax">Source syntax.</param>
    /// <param name="value">Number.</param>
    /// <param name="type">Declared column type, or null.</param>
    /// <returns>The SQL literal.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string WriteExact(LiteralSyntax syntax, object value, string? type) =>
        syntax.Exact(value is IFormattable number ? Text(number, null) : value.ToString()!, type);
}
