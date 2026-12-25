// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Numerics;
using ReactiveDB.UI.Data.Editing;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Data.Transfer;

/// <summary>Selects the column type of one source that holds the values of a column in another.</summary>
internal static class TypeMap
{
    /// <summary>Most digits of a SQLite column with numbers. Values with more digits than SQLite keeps are rejected one by one.</summary>
    private const int SqliteDigits = 18;

    /// <summary>Most digits of a MySQL number.</summary>
    private const int MySqlDigits = 65;

    /// <summary>Most decimals of a MySQL number.</summary>
    private const int MySqlDecimals = 30;

    /// <summary>Digits of an exact number whose source does not limit them.</summary>
    private const int UsualDigits = 38;

    /// <summary>Decimals of an exact number whose source does not limit them.</summary>
    private const int UsualDecimals = 10;

    /// <summary>Longest limited text of MySQL that leaves room for other columns.</summary>
    private const int MySqlText = 4000;

    /// <summary>Longest limited text of SQL Server.</summary>
    private const int SqlServerText = 4000;

    /// <summary>Longest text that every server can index.</summary>
    private const int KeyText = 255;

    /// <summary>Exact numbers.</summary>
    private const string Decimal = "DECIMAL";

    /// <summary>ReactiveDB types of whole numbers by the largest value.</summary>
    private static readonly (string Name, BigInteger Minimum, BigInteger Maximum)[] NativeIntegers =
    [
        ("TINYINT", sbyte.MinValue, sbyte.MaxValue),
        ("UTINYINT", byte.MinValue, byte.MaxValue),
        ("SMALLINT", short.MinValue, short.MaxValue),
        ("USMALLINT", ushort.MinValue, ushort.MaxValue),
        ("INTEGER", int.MinValue, int.MaxValue),
        ("UINTEGER", uint.MinValue, uint.MaxValue),
        ("BIGINT", long.MinValue, long.MaxValue),
        ("UBIGINT", ulong.MinValue, ulong.MaxValue),
        ("HUGEINT", (BigInteger)Int128.MinValue, (BigInteger)Int128.MaxValue),
    ];

    /// <summary>Server types of whole numbers by the largest value.</summary>
    private static readonly (string Name, BigInteger Minimum, BigInteger Maximum)[] ServerIntegers =
    [
        ("SMALLINT", short.MinValue, short.MaxValue),
        ("INTEGER", int.MinValue, int.MaxValue),
        ("BIGINT", long.MinValue, long.MaxValue),
    ];

    /// <summary>Gets the SQL writer of an adapter.</summary>
    /// <param name="provider">Relational adapter, or null for ReactiveDB.</param>
    /// <returns>SQL writer.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static ISqlDialect Dialect(ProviderDialect? provider) => provider is null ? SqlDialects.Native : SqlDialects.For(provider);

    /// <summary>Selects a type.</summary>
    /// <param name="format">Rules of the source column.</param>
    /// <param name="provider">Relational adapter of the destination, or null for ReactiveDB.</param>
    /// <param name="isKey">Whether the column belongs to a key or index, whose length servers limit.</param>
    /// <returns>Type in the words of the destination.</returns>
    internal static string For(ColumnFormat format, ProviderDialect? provider, bool isKey)
    {
        if (provider is null)
        {
            return Native(format);
        }

        if (provider == ProviderDialect.Sqlite)
        {
            return Sqlite(format);
        }

        return format.Kind switch
        {
            ValueKind.Integer => Integer(format, ServerIntegers) ?? Number(provider, UsualDigits, 0),
            ValueKind.Number => Exact(format, provider),
            ValueKind.Real when format.Storage == typeof(float) => provider == ProviderDialect.MySql ? "FLOAT" : "REAL",
            ValueKind.Text or ValueKind.Choice => Text(format, provider, isKey),
            ValueKind.Binary when isKey => provider.KeyBinary ?? provider.Types.Binary,
            ValueKind.Json when provider != ProviderDialect.SqlServer => "JSON",
            _ => provider.TypeFor(StoredFormats.For(format).Storage, isKey),
        };
    }

    /// <summary>Selects a ReactiveDB type.</summary>
    /// <param name="format">Rules of the source column.</param>
    /// <returns>Type.</returns>
    private static string Native(ColumnFormat format) => format.Kind switch
    {
        ValueKind.Boolean => "BOOLEAN",
        ValueKind.Integer => Integer(format, NativeIntegers) ?? "HUGEINT",
        ValueKind.Number when format.Storage == typeof(double) => "DOUBLE",
        ValueKind.Number when format.Precision == 0 => Arguments(Decimal, UsualDigits, UsualDecimals),
        ValueKind.Number => Arguments(Decimal, StoredFormats.Limited(format.Precision, format.Scale)),
        ValueKind.Real => format.Storage == typeof(float) ? "FLOAT" : "DOUBLE",
        ValueKind.Binary => "BLOB",
        ValueKind.Date => "DATE",
        ValueKind.Time => "TIME",
        ValueKind.Timestamp => "TIMESTAMP",
        ValueKind.Instant => "TIMESTAMPTZ",
        ValueKind.Identifier => "UUID",
        _ => "VARCHAR",
    };

    /// <summary>Selects a SQLite type. The names keep the meaning of dates and flags, which SQLite stores as text and numbers.</summary>
    /// <param name="format">Rules of the source column.</param>
    /// <returns>Type.</returns>
    private static string Sqlite(ColumnFormat format) => format.Kind switch
    {
        ValueKind.Boolean => "BOOLEAN",
        ValueKind.Integer => format.Maximum > long.MaxValue || format.Minimum < long.MinValue ? "TEXT" : "INTEGER",
        ValueKind.Number when format.Storage == typeof(double) => "NUMERIC",
        ValueKind.Number when format.Precision is > 0 and <= SqliteDigits => Arguments(Decimal, format.Precision, format.Scale),
        ValueKind.Real => "REAL",
        ValueKind.Binary => "BLOB",
        ValueKind.Untyped when !format.HasExactTypes => "BLOB",
        ValueKind.Date => "DATE",
        ValueKind.Time => "TIME",
        ValueKind.Timestamp => "TIMESTAMP",
        ValueKind.Identifier => "UUID",
        ValueKind.Json => "JSON",
        _ => "TEXT",
    };

    /// <summary>Selects the narrowest whole number.</summary>
    /// <param name="format">Rules of the source column.</param>
    /// <param name="types">Types from narrow to wide.</param>
    /// <returns>Type, or null when none is wide enough.</returns>
    private static string? Integer(ColumnFormat format, (string Name, BigInteger Minimum, BigInteger Maximum)[] types)
    {
        foreach (var (name, minimum, maximum) in types)
        {
            if (format.Minimum >= minimum && format.Maximum <= maximum)
            {
                return name;
            }
        }

        return null;
    }

    /// <summary>Selects the type of an exact number on a server.</summary>
    /// <param name="format">Rules of the source column.</param>
    /// <param name="provider">Adapter of the destination.</param>
    /// <returns>Type.</returns>
    private static string Exact(ColumnFormat format, ProviderDialect provider)
    {
        if (format.Storage == typeof(double))
        {
            return provider.Types.Double;
        }

        return format.Precision == 0 ? provider.Types.Decimal : Number(provider, format.Precision, format.Scale);
    }

    /// <summary>Writes the type of an exact number within the limits of a server.</summary>
    /// <param name="provider">Adapter of the destination.</param>
    /// <param name="precision">Digits.</param>
    /// <param name="scale">Digits after the decimal point.</param>
    /// <returns>Type.</returns>
    private static string Number(ProviderDialect provider, int precision, int scale)
    {
        if (provider == ProviderDialect.PostgreSql)
        {
            return Arguments("numeric", precision, scale);
        }

        return provider == ProviderDialect.MySql
            ? Arguments(Decimal, Math.Min(precision, MySqlDigits), Math.Min(scale, MySqlDecimals))
            : Arguments("decimal", StoredFormats.Limited(precision, scale));
    }

    /// <summary>Selects the type of text on a server.</summary>
    /// <param name="format">Rules of the source column.</param>
    /// <param name="provider">Adapter of the destination.</param>
    /// <param name="isKey">Whether the column belongs to a key or index.</param>
    /// <returns>Type.</returns>
    private static string Text(ColumnFormat format, ProviderDialect provider, bool isKey)
    {
        var limit = provider == ProviderDialect.SqlServer ? SqlServerText : MySqlText;
        if (isKey && provider.KeyText is { } key && format.Length is 0 or > KeyText)
        {
            return key;
        }

        if (format.Length is 0 || format.Length > limit)
        {
            return provider.Types.Text;
        }

        var name = provider == ProviderDialect.SqlServer ? "nvarchar" : "varchar";
        return string.Create(CultureInfo.InvariantCulture, $"{name}({format.Length})");
    }

    /// <summary>Writes the type of exact numbers.</summary>
    /// <param name="name">Name of the type.</param>
    /// <param name="format">Digits and decimals.</param>
    /// <returns>Type.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string Arguments(string name, ColumnFormat format) => Arguments(name, format.Precision, format.Scale);

    /// <summary>Writes a type with two arguments.</summary>
    /// <param name="name">Name.</param>
    /// <param name="precision">Digits.</param>
    /// <param name="scale">Digits after the decimal point.</param>
    /// <returns>Type.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string Arguments(string name, int precision, int scale) => string.Create(CultureInfo.InvariantCulture, $"{name}({precision},{scale})");
}
