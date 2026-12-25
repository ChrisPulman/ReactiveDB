// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections;
using System.Collections.Frozen;
using System.Data;
using System.Data.Common;
using System.Globalization;
using Microsoft.Data.SqlClient;
using Microsoft.Data.Sqlite;
using MySqlConnector;
using Npgsql;
using NpgsqlTypes;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Data.Editing;

/// <summary>Creates parameters whose type is the type of the column, so that servers neither guess a type nor convert the column.</summary>
internal static class ServerParameters
{
    /// <summary>Hours and minutes of an offset, and seconds with every fraction digit.</summary>
    private const string OffsetTimePattern = "HH:mm:ss.FFFFFFzzz";

    /// <summary>SQL Server parameter types by type name. A type that is not listed uses the type of the value.</summary>
    private static readonly FrozenDictionary<string, SqlDbType> SqlServerTypes = new Dictionary<string, SqlDbType>(StringComparer.Ordinal)
    {
        ["BIT"] = SqlDbType.Bit,
        ["TINYINT"] = SqlDbType.TinyInt,
        ["SMALLINT"] = SqlDbType.SmallInt,
        ["INT"] = SqlDbType.Int,
        ["BIGINT"] = SqlDbType.BigInt,
        ["REAL"] = SqlDbType.Real,
        ["FLOAT"] = SqlDbType.Float,
        ["DECIMAL"] = SqlDbType.Decimal,
        ["NUMERIC"] = SqlDbType.Decimal,
        ["MONEY"] = SqlDbType.Money,
        ["SMALLMONEY"] = SqlDbType.SmallMoney,
        ["CHAR"] = SqlDbType.Char,
        ["VARCHAR"] = SqlDbType.VarChar,
        ["TEXT"] = SqlDbType.Text,
        ["NCHAR"] = SqlDbType.NChar,
        ["NVARCHAR"] = SqlDbType.NVarChar,
        ["NTEXT"] = SqlDbType.NText,
        ["SYSNAME"] = SqlDbType.NVarChar,
        ["XML"] = SqlDbType.Xml,
        ["BINARY"] = SqlDbType.Binary,
        ["VARBINARY"] = SqlDbType.VarBinary,
        ["IMAGE"] = SqlDbType.Image,
        ["UNIQUEIDENTIFIER"] = SqlDbType.UniqueIdentifier,
        ["DATE"] = SqlDbType.Date,
        ["TIME"] = SqlDbType.Time,
        ["SMALLDATETIME"] = SqlDbType.SmallDateTime,
        ["DATETIME"] = SqlDbType.DateTime,
        ["DATETIME2"] = SqlDbType.DateTime2,
        ["DATETIMEOFFSET"] = SqlDbType.DateTimeOffset,
        ["ROWVERSION"] = SqlDbType.Timestamp,
        ["TIMESTAMP"] = SqlDbType.Timestamp,
    }.ToFrozenDictionary(StringComparer.Ordinal);

    /// <summary>Creates a parameter.</summary>
    /// <param name="provider">Relational adapter.</param>
    /// <param name="name">Marker in the statement.</param>
    /// <param name="value">Value.</param>
    /// <param name="column">Column that receives the value or is compared with it.</param>
    /// <returns>The parameter.</returns>
    internal static DbParameter Create(ProviderDialect provider, string name, object value, ColumnModel column)
    {
        var plain = Plain(value);
        if (ReferenceEquals(provider, ProviderDialect.Sqlite))
        {
            return new SqliteParameter(name, Sqlite(plain));
        }

        if (ReferenceEquals(provider, ProviderDialect.PostgreSql))
        {
            return PostgreSql(name, plain, ColumnFormats.For(provider, column));
        }

        return ReferenceEquals(provider, ProviderDialect.MySql)
            ? new MySqlParameter(name, plain is DateTimeOffset instant ? instant.UtcDateTime : plain)
            : SqlServer(name, plain, column);
    }

    /// <summary>Converts a value of ReactiveDB to one that every driver knows.</summary>
    /// <param name="value">Value.</param>
    /// <returns>The value, bytes, or text.</returns>
    private static object Plain(object value) => value switch
    {
        Blob blob => blob.Bytes.ToArray(),
        Guid or DateOnly or TimeOnly or TimeSpan or DateTimeOffset or Array or BitArray => value,
        _ => Convert.GetTypeCode(value) is TypeCode.Object ? CellText.Format(value) : value,
    };

    /// <summary>Reports whether a value is a whole number that some drivers lack.</summary>
    /// <param name="value">Value.</param>
    /// <returns>Whether the type is unsigned or a signed byte.</returns>
    private static bool IsUnusualInteger(object value) => Convert.GetTypeCode(value) is TypeCode.SByte or TypeCode.UInt16 or TypeCode.UInt32 or TypeCode.UInt64;

    /// <summary>Converts a value to one of the types that SQLite stores.</summary>
    /// <param name="value">Value.</param>
    /// <returns>An integer, a real number, text or bytes. Text of an exact number becomes a number in a numeric column.</returns>
    private static object Sqlite(object value) => Convert.GetTypeCode(value) switch
    {
        TypeCode.Boolean => Convert.ToInt64(value, CultureInfo.InvariantCulture),
        TypeCode.UInt64 or TypeCode.Decimal or TypeCode.DateTime => CellText.Format(value),
        TypeCode.Object => value is byte[] ? value : CellText.Format(value),
        _ => value,
    };

    /// <summary>Creates a PostgreSQL parameter. Text is sent without a type, so that the server reads it as the type of the column.</summary>
    /// <param name="name">Marker.</param>
    /// <param name="value">Value.</param>
    /// <param name="format">Column rules.</param>
    /// <returns>The parameter.</returns>
    private static NpgsqlParameter PostgreSql(string name, object value, ColumnFormat format) => value switch
    {
        DateTime time => new(name, DateTime.SpecifyKind(time, format.Kind is ValueKind.Instant ? DateTimeKind.Utc : DateTimeKind.Unspecified)),
        DateTimeOffset instant when format.Kind is ValueKind.Instant => new(name, instant.UtcDateTime),
        DateTimeOffset instant => Untyped(name, instant.ToString(OffsetTimePattern, CultureInfo.InvariantCulture)),
        string text => Untyped(name, text),
        Array items and not byte[] => Untyped(name, ValueText.For(items, format)),
        _ => IsUnusualInteger(value) || value is byte ? Untyped(name, CellText.Format(value)) : new(name, value),
    };

    /// <summary>Creates a PostgreSQL parameter with text of an unknown type.</summary>
    /// <param name="name">Marker.</param>
    /// <param name="text">Text.</param>
    /// <returns>The parameter.</returns>
    private static NpgsqlParameter Untyped(string name, string text) => new(name, NpgsqlDbType.Unknown) { Value = text };

    /// <summary>Creates a SQL Server parameter with the type of the column.</summary>
    /// <param name="name">Marker.</param>
    /// <param name="value">Value.</param>
    /// <param name="column">Column.</param>
    /// <returns>The parameter.</returns>
    private static SqlParameter SqlServer(string name, object value, ColumnModel column)
    {
        var plain = IsUnusualInteger(value) ? Convert.ToDecimal(value, CultureInfo.InvariantCulture) : value;
        var declared = DeclaredType.Parse(column.Type);

        // Text for a column of another type is converted by the server, because the driver would read it with the culture of this computer.
        return SqlServerTypes.TryGetValue(declared.Name, out var type) && (plain is not string || ColumnFormats.For(ProviderDialect.SqlServer, column.Type).Kind is ValueKind.Text)
            ? new(name, type) { Value = plain }
            : new(name, plain);
    }
}
