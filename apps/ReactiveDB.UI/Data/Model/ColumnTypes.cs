// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Frozen;
using System.Globalization;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Data.Model;

/// <summary>Finds the type of another SQL dialect that holds the same values.</summary>
internal static class ColumnTypes
{
    /// <summary>Digits after the decimal point when a source does not limit them.</summary>
    private const int DefaultScale = 10;

    /// <summary>Bits of the largest whole number that every source has.</summary>
    private const int LongBits = 64;

    /// <summary>Bits of an ordinary whole number.</summary>
    private const int IntegerBits = 32;

    /// <summary>Bits of a small whole number.</summary>
    private const int ShortBits = 16;

    /// <summary>Bits of the smallest whole number.</summary>
    private const int ByteBits = 8;

    /// <summary>Bits of an approximate number that a small type holds.</summary>
    private const int RealBits = 24;

    /// <summary>Type of true and false in some sources, and of any number of bits in others.</summary>
    private const string Bits = "bit";

    /// <summary>Type names that mean the same everywhere.</summary>
    private static readonly FrozenDictionary<string, string> NoAliases = FrozenDictionary<string, string>.Empty;

    /// <summary>Words by which SQLite chooses how it stores a declared type.</summary>
    private static readonly (string Word, TypeShape Shape)[] Affinities =
    [
        ("int", new(TypeFamily.Integer, LongBits)),
        ("char", new(TypeFamily.Text)),
        ("clob", new(TypeFamily.Text)),
        ("text", new(TypeFamily.Text)),
        ("blob", new(TypeFamily.Binary)),
        ("real", new(TypeFamily.Real, 53)),
        ("floa", new(TypeFamily.Real, 53)),
        ("doub", new(TypeFamily.Real, 53)),
    ];

    /// <summary>Reads the values that a declared type holds.</summary>
    /// <param name="source">Dialect of the type.</param>
    /// <param name="type">Declared type.</param>
    /// <returns>Its shape.</returns>
    internal static TypeShape ShapeOf(ISqlDialect source, string type)
    {
        var name = TypeText.Parse(type, NoAliases).Name;
        if (source == SqlDialects.PostgreSql)
        {
            return name.StartsWith(Bits, StringComparison.Ordinal) || PostgreSqlTypes.IsArray(type) ? default : PostgreSqlTypes.Shape(type);
        }

        if (source == SqlDialects.MySql)
        {
            return MySqlShape(type);
        }

        if (source == SqlDialects.SqlServer)
        {
            return SqlServerTypes.Shape(type);
        }

        return source == SqlDialects.Sqlite ? SqliteShape(type) : NativeShape(type, name);
    }

    /// <summary>Finds the type of another dialect for a column.</summary>
    /// <param name="column">Column of the source.</param>
    /// <param name="source">Dialect of the source.</param>
    /// <param name="target">Dialect that needs the type.</param>
    /// <param name="isKey">Whether the column belongs to a key, reference or index.</param>
    /// <param name="problem">Receives what gets lost, or null.</param>
    /// <returns>The type.</returns>
    internal static string Translate(ColumnModel column, ISqlDialect source, ISqlDialect target, bool isKey, out string? problem)
    {
        var table = TypeTable.For(target);
        var shape = ShapeOf(source, column.Type);
        var size = IsUnsigned(column.Type) ? shape.Size + 1 : shape.Size;
        problem = shape.Family is TypeFamily.Instant && target == SqlDialects.MySql ? $"{column.Name} holds points in time, which become UTC without an offset." : null;
        return shape.Family switch
        {
            TypeFamily.Integer => Whole(table, size),
            TypeFamily.Decimal => Exact(table, column, shape, out problem),
            TypeFamily.Real => shape.Size <= RealBits ? table.Real : table.Names.Double,
            TypeFamily.Text => Text(table, column, shape.Size, isKey, out problem),
            TypeFamily.Json => table.Json,
            TypeFamily.Other => Unknown(table, column, isKey, out problem),
            _ => Named(table.Names, shape.Family),
        };
    }

    /// <summary>Reports whether a type holds only positive numbers, which need one more bit elsewhere.</summary>
    /// <param name="type">Declared type.</param>
    /// <returns>Whether it does.</returns>
    internal static bool IsUnsigned(string type) =>
        type.EndsWith(" unsigned", StringComparison.OrdinalIgnoreCase)
        || (type.StartsWith('U') && type.EndsWith("INT", StringComparison.OrdinalIgnoreCase))
        || type.Equals("UINTEGER", StringComparison.OrdinalIgnoreCase);

    /// <summary>Reads a type of the ReactiveDB engine, where a bit type holds any number of bits.</summary>
    /// <param name="type">Declared type.</param>
    /// <param name="name">Type without its arguments.</param>
    /// <returns>Its shape.</returns>
    private static TypeShape NativeShape(string type, string name)
    {
        if (name is Bits)
        {
            return default;
        }

        var shape = TypeShape.Of(TypeText.Parse(NativeTypes.TryParse(type)?.Name ?? type, NoAliases));
        return shape.Family is TypeFamily.Text ? shape with { Size = Length(type) } : shape;
    }

    /// <summary>Reads a type of MySQL, where small numbers of one digit hold true and false.</summary>
    /// <param name="type">Declared type.</param>
    /// <returns>Its shape.</returns>
    private static TypeShape MySqlShape(string type)
    {
        var parsed = TypeText.Parse(type, NoAliases);
        return parsed switch
        {
            { Name: "tinyint", Arguments: "1" } => new(TypeFamily.Boolean),
            { Name: Bits, Arguments: not ("" or "1") } => new(TypeFamily.Integer, LongBits + 1),
            _ => MySqlTypes.Shape(type),
        };
    }

    /// <summary>Reads a type of SQLite, which accepts any name and stores whole numbers with 64 bits.</summary>
    /// <param name="type">Declared type.</param>
    /// <returns>Its shape.</returns>
    private static TypeShape SqliteShape(string type)
    {
        var shape = TypeShape.Of(TypeText.Parse(type, NoAliases));
        if (shape.Family is not (TypeFamily.Other or TypeFamily.Integer or TypeFamily.Real))
        {
            return shape;
        }

        foreach (var (word, affinity) in Affinities)
        {
            if (type.Contains(word, StringComparison.OrdinalIgnoreCase))
            {
                return affinity;
            }
        }

        return type.Length == 0 ? new(TypeFamily.Text) : new(TypeFamily.Decimal, Scale: int.MaxValue);
    }

    /// <summary>Reads the length of a text type.</summary>
    /// <param name="type">Declared type.</param>
    /// <returns>The length, or the largest number when there is none.</returns>
    private static int Length(string type) => int.TryParse(TypeText.Parse(type, NoAliases).Arguments, CultureInfo.InvariantCulture, out var length) ? length : int.MaxValue;

    /// <summary>Selects a type of whole numbers.</summary>
    /// <param name="table">Names of the target.</param>
    /// <param name="bits">Bits of the largest number.</param>
    /// <returns>The type.</returns>
    private static string Whole(TypeTable table, int bits) => bits switch
    {
        <= ByteBits => table.Tiny,
        <= ShortBits => table.Small,
        <= IntegerBits => table.Names.Integer,
        <= LongBits => table.Names.Long,
        _ => table.Huge,
    };

    /// <summary>Selects a type of exact numbers.</summary>
    /// <param name="table">Names of the target.</param>
    /// <param name="column">Column of the source.</param>
    /// <param name="shape">Values of the column.</param>
    /// <param name="problem">Receives what gets lost, or null.</param>
    /// <returns>The type.</returns>
    private static string Exact(TypeTable table, ColumnModel column, TypeShape shape, out string? problem)
    {
        problem = null;
        if (shape.Size is int.MaxValue)
        {
            if (table.Names.Decimal.Contains('(', StringComparison.Ordinal))
            {
                problem = $"{column.Name} holds any number of digits. {table.Names.Decimal} keeps {DefaultScale} of them after the decimal point.";
            }

            return table.Names.Decimal;
        }

        var digits = Math.Min(shape.Size, table.Digits);
        if (digits < shape.Size)
        {
            problem = $"{column.Name} has {shape.Size} digits, of which {digits} are kept.";
        }

        return string.Create(CultureInfo.InvariantCulture, $"{table.Exact}({digits},{Math.Min(shape.Scale, digits)})");
    }

    /// <summary>Selects a text type.</summary>
    /// <param name="table">Names of the target.</param>
    /// <param name="column">Column of the source.</param>
    /// <param name="length">Most characters.</param>
    /// <param name="isKey">Whether the text must be indexed.</param>
    /// <param name="problem">Receives what gets lost, or null.</param>
    /// <returns>The type.</returns>
    private static string Text(TypeTable table, ColumnModel column, int length, bool isKey, out string? problem)
    {
        problem = null;
        if (isKey && table.KeyLength is { } limit && length > limit)
        {
            problem = $"{column.Name} belongs to a key or index, so its text is limited to {limit} characters.";
            length = limit;
        }

        return length <= table.Length ? string.Create(CultureInfo.InvariantCulture, $"{table.Limited}({length})") : table.Names.Text;
    }

    /// <summary>Selects the type for values that only their source knows.</summary>
    /// <param name="table">Names of the target.</param>
    /// <param name="column">Column of the source.</param>
    /// <param name="isKey">Whether the text must be indexed.</param>
    /// <param name="problem">Receives what gets lost.</param>
    /// <returns>The type.</returns>
    private static string Unknown(TypeTable table, ColumnModel column, bool isKey, out string? problem)
    {
        var type = Text(table, column, int.MaxValue, isKey, out _);
        problem = $"{column.Name} has the type {(column.Type.Length == 0 ? "of a program" : column.Type)}, which becomes text.";
        return type;
    }

    /// <summary>Selects a type that has the same meaning in every source.</summary>
    /// <param name="names">Names of the target.</param>
    /// <param name="family">Kind of values.</param>
    /// <returns>The type.</returns>
    private static string Named(SqlTypeNames names, TypeFamily family) => family switch
    {
        TypeFamily.Boolean => names.Boolean,
        TypeFamily.Date => names.Date,
        TypeFamily.Time => names.Time,
        TypeFamily.Timestamp => names.Timestamp,
        TypeFamily.Instant => names.Instant,
        TypeFamily.Binary => names.Binary,
        TypeFamily.Identifier => names.Identifier,
        _ => names.Text,
    };
}
