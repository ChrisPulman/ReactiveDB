// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Frozen;
using System.Data;
using System.Numerics;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Data.Model;

/// <summary>Finds the C# types of values.</summary>
internal static class CSharpTypes
{
    /// <summary>Type of values that differ between rows.</summary>
    internal const string Any = "object";

    /// <summary>Types with a keyword or a public name.</summary>
    private static readonly FrozenDictionary<Type, string> Names = new Dictionary<Type, string>
    {
        [typeof(bool)] = "bool",
        [typeof(sbyte)] = "sbyte",
        [typeof(byte)] = "byte",
        [typeof(short)] = "short",
        [typeof(ushort)] = "ushort",
        [typeof(int)] = "int",
        [typeof(uint)] = "uint",
        [typeof(long)] = "long",
        [typeof(ulong)] = "ulong",
        [typeof(float)] = "float",
        [typeof(double)] = "double",
        [typeof(decimal)] = "decimal",
        [typeof(string)] = "string",
        [typeof(byte[])] = "byte[]",
        [typeof(Int128)] = nameof(Int128),
        [typeof(UInt128)] = nameof(UInt128),
        [typeof(BigInteger)] = "System.Numerics.BigInteger",
        [typeof(ExactDecimal)] = nameof(ExactDecimal),
        [typeof(DateOnly)] = nameof(DateOnly),
        [typeof(TimeOnly)] = nameof(TimeOnly),
        [typeof(TimeWithOffset)] = nameof(TimeWithOffset),
        [typeof(DateTime)] = nameof(DateTime),
        [typeof(DateTimeOffset)] = nameof(DateTimeOffset),
        [typeof(TimeSpan)] = nameof(TimeSpan),
        [typeof(Interval)] = nameof(Interval),
        [typeof(Guid)] = nameof(Guid),
        [typeof(Blob)] = nameof(Blob),
        [typeof(BitString)] = nameof(BitString),
    }.ToFrozenDictionary();

    /// <summary>Declared types of the ReactiveDB engine.</summary>
    private static readonly FrozenDictionary<string, Type> Native = new Dictionary<string, Type>
    {
        ["VARCHAR"] = typeof(string),
        ["JSON"] = typeof(string),
        ["BOOLEAN"] = typeof(bool),
        ["TINYINT"] = typeof(sbyte),
        ["SMALLINT"] = typeof(short),
        ["INTEGER"] = typeof(int),
        ["BIGINT"] = typeof(long),
        ["HUGEINT"] = typeof(Int128),
        ["UTINYINT"] = typeof(byte),
        ["USMALLINT"] = typeof(ushort),
        ["UINTEGER"] = typeof(uint),
        ["UBIGINT"] = typeof(ulong),
        ["UHUGEINT"] = typeof(UInt128),
        ["FLOAT"] = typeof(float),
        ["DOUBLE"] = typeof(double),
        ["DATE"] = typeof(DateOnly),
        ["TIME"] = typeof(TimeOnly),
        ["TIMETZ"] = typeof(TimeWithOffset),
        ["TIMESTAMP"] = typeof(DateTime),
        ["TIMESTAMPTZ"] = typeof(DateTimeOffset),
        ["INTERVAL"] = typeof(Interval),
        ["UUID"] = typeof(Guid),
        ["BLOB"] = typeof(Blob),
        ["BIT"] = typeof(BitString),
    }.ToFrozenDictionary();

    /// <summary>Methods of a record that read a type.</summary>
    private static readonly FrozenDictionary<string, string> Getters = new Dictionary<string, string>
    {
        ["bool"] = nameof(IDataRecord.GetBoolean),
        ["byte"] = nameof(IDataRecord.GetByte),
        ["short"] = nameof(IDataRecord.GetInt16),
        ["int"] = nameof(IDataRecord.GetInt32),
        ["long"] = nameof(IDataRecord.GetInt64),
        ["float"] = nameof(IDataRecord.GetFloat),
        ["double"] = nameof(IDataRecord.GetDouble),
        ["decimal"] = nameof(IDataRecord.GetDecimal),
        ["string"] = nameof(IDataRecord.GetString),
        [nameof(DateTime)] = nameof(IDataRecord.GetDateTime),
        [nameof(Guid)] = nameof(IDataRecord.GetGuid),
    }.ToFrozenDictionary();

    /// <summary>Types that servers return for a declared one.</summary>
    private static readonly FrozenDictionary<TypeFamily, Type> Servers = new Dictionary<TypeFamily, Type>
    {
        [TypeFamily.Text] = typeof(string),
        [TypeFamily.Json] = typeof(string),
        [TypeFamily.Decimal] = typeof(decimal),
        [TypeFamily.Real] = typeof(double),
        [TypeFamily.Boolean] = typeof(bool),
        [TypeFamily.Date] = typeof(DateOnly),
        [TypeFamily.Time] = typeof(TimeOnly),
        [TypeFamily.Timestamp] = typeof(DateTime),
        [TypeFamily.Binary] = typeof(byte[]),
        [TypeFamily.Identifier] = typeof(Guid),
    }.ToFrozenDictionary();

    /// <summary>Names the type of a value.</summary>
    /// <param name="type">Type, or null when it is unknown.</param>
    /// <returns>C# text that compiles everywhere.</returns>
    internal static string NameOf(Type? type) => type is null ? Any : Names.GetValueOrDefault(type, Any);

    /// <summary>Finds the type of a column without values.</summary>
    /// <param name="dialect">Dialect of the source.</param>
    /// <param name="type">Declared type.</param>
    /// <returns>The type, or null when only values tell it.</returns>
    internal static Type? Of(ISqlDialect dialect, string type)
    {
        if (dialect == SqlDialects.Native)
        {
            var name = NativeTypes.TryParse(type)?.Name ?? string.Empty;
            return name.StartsWith("DECIMAL", StringComparison.Ordinal) ? typeof(decimal) : Native.GetValueOrDefault(name);
        }

        return dialect == SqlDialects.Sqlite
            ? Stored(ColumnTypes.ShapeOf(dialect, type).Family)
            : Provider(dialect, ColumnTypes.ShapeOf(dialect, type), ColumnTypes.IsUnsigned(type));
    }

    /// <summary>Writes the expression that reads a value of a provider.</summary>
    /// <param name="dialect">Dialect of the source.</param>
    /// <param name="type">Type of the property.</param>
    /// <param name="index">Zero-based column.</param>
    /// <returns>C# text that uses a record with the name row.</returns>
    internal static string Read(ISqlDialect dialect, string type, int index) => type switch
    {
        Any => $"row.GetValue({index})",

        // MySQL and SQL Server return a date with a time, and a time of day as a duration.
        nameof(DateOnly) when dialect != SqlDialects.PostgreSql => $"DateOnly.FromDateTime(row.GetDateTime({index}))",
        nameof(TimeOnly) when dialect != SqlDialects.PostgreSql => $"TimeOnly.FromTimeSpan((TimeSpan)row.GetValue({index}))",
        _ => Getters.TryGetValue(type, out var getter) ? $"row.{getter}({index})" : $"({type})row.GetValue({index})",
    };

    /// <summary>Finds the type that SQLite stores for a declared one.</summary>
    /// <param name="family">Kind of the declared type.</param>
    /// <returns>The type, or null when only values tell it.</returns>
    private static Type? Stored(TypeFamily family) => family switch
    {
        TypeFamily.Integer or TypeFamily.Boolean => typeof(long),
        TypeFamily.Real or TypeFamily.Decimal => typeof(double),
        TypeFamily.Binary => typeof(byte[]),
        TypeFamily.Other => null,
        _ => typeof(string),
    };

    /// <summary>Finds the type that a server returns for a declared one.</summary>
    /// <param name="dialect">Dialect of the server.</param>
    /// <param name="shape">Declared values.</param>
    /// <param name="isUnsigned">Whether the numbers have no sign.</param>
    /// <returns>The type, or null when only values tell it.</returns>
    private static Type? Provider(ISqlDialect dialect, TypeShape shape, bool isUnsigned) => shape.Family switch
    {
        TypeFamily.Integer => Whole(isUnsigned ? shape.Size + 1 : shape.Size, dialect == SqlDialects.SqlServer),
        TypeFamily.Instant => dialect == SqlDialects.SqlServer ? typeof(DateTimeOffset) : typeof(DateTime),
        _ => Servers.GetValueOrDefault(shape.Family),
    };

    /// <summary>Finds the type of a whole number.</summary>
    /// <param name="bits">Size of the number.</param>
    /// <param name="isExact">Whether the provider converts small numbers only to their own type.</param>
    /// <returns>The type.</returns>
    private static Type Whole(int bits, bool isExact)
    {
        const int longBits = 64;
        const int integerBits = 32;
        const int shortBits = 16;
        const int byteBits = 8;
        return bits switch
        {
            > longBits => typeof(decimal),
            > integerBits => typeof(long),
            > shortBits => typeof(int),
            _ when !isExact => typeof(int),
            > byteBits => typeof(short),
            _ => typeof(byte),
        };
    }
}
