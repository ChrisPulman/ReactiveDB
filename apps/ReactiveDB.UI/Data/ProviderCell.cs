// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data;
using System.Data.SqlTypes;
using System.Globalization;
using System.Net;
using System.Net.NetworkInformation;
using Microsoft.Data.SqlClient;
using MySqlConnector;
using Npgsql;
using Npgsql.PostgresTypes;
using NpgsqlTypes;

namespace ReactiveDB.UI.Data;

/// <summary>Reads provider values, including those that .NET types cannot hold.</summary>
internal static class ProviderCell
{
    /// <summary>Most decimals of a .NET number.</summary>
    private const int MaximumScale = 28;

    /// <summary>Parts of a .NET number, the last of which holds its sign and scale.</summary>
    private const int NumberParts = 4;

    /// <summary>Part of a .NET number with its highest digits.</summary>
    private const int HighestPart = 2;

    /// <summary>Copies one value.</summary>
    /// <param name="reader">Reader or record positioned on a row.</param>
    /// <param name="index">Zero-based column.</param>
    /// <returns>A CLR value, exact text when no CLR type holds it, or null.</returns>
    /// <exception cref="FormatException">The provider cannot read the value.</exception>
    internal static object? Read(IDataRecord reader, int index)
    {
        if (reader.IsDBNull(index))
        {
            return null;
        }

        try
        {
            return reader switch
            {
                SqlDataReader server when server.GetDataTypeName(index) is var type && type.Contains('.') => Clr(server, index, type),
                MySqlDataReader server => MySql(server, index),
                _ => Portable(reader, index, reader.GetValue(index)),
            };
        }
        catch (Exception error) when (error is InvalidCastException or OverflowException or FormatException or ArgumentOutOfRangeException)
        {
            return TryExact(reader, index) ?? throw new FormatException(
                $"Column '{reader.GetName(index)}' has a {reader.GetDataTypeName(index)} value that cannot be read. Convert it to text in the query, for example with CAST.",
                error);
        }
    }

    /// <summary>Reads a value whose type is a .NET class on the server, which has a name with a database and a schema. The provider would look for that class here.</summary>
    /// <param name="reader">Reader positioned on the row.</param>
    /// <param name="index">Zero-based column.</param>
    /// <param name="type">Complete name of the type.</param>
    /// <returns>The text that the server shows, or the stored bytes of any other type.</returns>
    private static object Clr(SqlDataReader reader, int index, string type)
    {
        using var stream = reader.GetStream(index);
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        var data = buffer.ToArray();
        return type[(type.LastIndexOf('.') + 1)..] switch
        {
            "hierarchyid" => SqlServerPath.Format(data),
            "geography" => SqlServerShape.Format(data, true),
            "geometry" => SqlServerShape.Format(data, false),
            _ => null,
        } ?? (object)data;
    }

    /// <summary>Reads a MySQL value. The provider rounds a number with more digits than a .NET type has.</summary>
    /// <param name="reader">Reader positioned on the row.</param>
    /// <param name="index">Zero-based column.</param>
    /// <returns>The CLR value.</returns>
    private static object? MySql(MySqlDataReader reader, int index) => reader.GetValue(index) switch
    {
        MySqlDateTime { IsValidDateTime: true } time => Date(reader, index, time.GetDateTime()),
        MySqlDateTime time => Incomplete(time),
        decimal number when IsFull(number) => Wide(number, reader.GetMySqlDecimal(index).ToString()),
        var value => Portable(reader, index, value),
    };

    /// <summary>Replaces values that only one provider understands.</summary>
    /// <param name="reader">Reader positioned on the row.</param>
    /// <param name="index">Zero-based column.</param>
    /// <param name="value">Provider value.</param>
    /// <returns>The CLR value.</returns>
    private static object? Portable(IDataRecord reader, int index, object value) => value switch
    {
        DateTime time when reader is SqlDataReader => Date(reader, index, time),

        // PostgreSQL and SQL Server use it for an interval and a time of day. MySQL has a single type for both.
        TimeSpan when reader is NpgsqlDataReader => Exact(reader, index) ?? value,
        TimeSpan { Ticks: >= 0 and < TimeSpan.TicksPerDay } time => TimeOnly.FromTimeSpan(time),
        TimeSpan time => PostgreSqlTime.Clock(time.Ticks / TimeSpan.TicksPerMicrosecond),

        // The provider returns a wrong time without an error when PostgreSQL has one that is infinite or far away.
        DateTime when reader is NpgsqlDataReader server && !PostgreSqlTime.IsOrdinary(server.GetFieldValue<long>(index)) => Exact(reader, index) ?? value,
        DateOnly date when reader is NpgsqlDataReader && (date == DateOnly.MinValue || date == DateOnly.MaxValue) => Exact(reader, index) ?? value,

        // The only PostgreSQL value with an offset is a time of day. The provider adds a date to it.
        DateTimeOffset time when reader is NpgsqlDataReader => time.ToString(time.Offset.Minutes == 0 ? "HH:mm:ss.FFFFFFzz" : "HH:mm:ss.FFFFFFzzz", CultureInfo.InvariantCulture),
        IPAddress when reader is NpgsqlDataReader server => server.GetFieldValue<NpgsqlInet>(index).ToString(),
        PhysicalAddress address => string.Join(':', Array.ConvertAll(address.GetAddressBytes(), static part => part.ToString("x2", CultureInfo.InvariantCulture))),
        _ => value,
    };

    /// <summary>Reads a value that the provider refused.</summary>
    /// <param name="reader">Reader positioned on the row.</param>
    /// <param name="index">Zero-based column.</param>
    /// <returns>An exact number, exact text or a list, or null when the type is unknown.</returns>
    private static object? TryExact(IDataRecord reader, int index)
    {
        try
        {
            return Exact(reader, index);
        }
        catch (Exception error) when (error is InvalidCastException or NotSupportedException)
        {
            return null;
        }
    }

    /// <summary>Reads a value that its CLR type cannot hold.</summary>
    /// <param name="reader">Reader positioned on the row.</param>
    /// <param name="index">Zero-based column.</param>
    /// <returns>An exact number, exact text or a list, or null when the type is unknown.</returns>
    private static object? Exact(IDataRecord reader, int index) => reader switch
    {
        NpgsqlDataReader server => PostgreSql(server, index),
        MySqlDataReader server when server.GetFieldType(index) == typeof(decimal) => Number(server.GetMySqlDecimal(index).ToString()),
        SqlDataReader server when server.GetSqlValue(index) is SqlDecimal { IsNull: false } number => Number(number.ToString()),
        _ => null,
    };

    /// <summary>Decodes the binary form of a PostgreSQL value.</summary>
    /// <param name="reader">Reader positioned on the row.</param>
    /// <param name="index">Zero-based column.</param>
    /// <returns>The value, or null when the type is unknown.</returns>
    private static object? PostgreSql(NpgsqlDataReader reader, int index)
    {
        using var stream = reader.GetStream(index);
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        var data = buffer.GetBuffer().AsSpan(0, (int)buffer.Length);
        return reader.GetPostgresType(index) is PostgresArrayType ? PostgreSqlBinary.Array(data) : PostgreSqlBinary.Decode(reader.GetDataTypeOID(index), data);
    }

    /// <summary>Formats a MySQL date without a day, month or year, which .NET types cannot hold.</summary>
    /// <param name="time">Provider value.</param>
    /// <returns>The date, and the time unless it is midnight.</returns>
    private static string Incomplete(MySqlDateTime time)
    {
        var clock = new TimeSpan(0, time.Hour, time.Minute, time.Second, 0, time.Microsecond);
        return $"{time.Year:0000}-{time.Month:00}-{time.Day:00}{(clock == TimeSpan.Zero ? string.Empty : $" {PostgreSqlTime.Clock(clock.Ticks / TimeSpan.TicksPerMicrosecond)}")}";
    }

    /// <summary>Removes the midnight that some providers add to a calendar date.</summary>
    /// <param name="reader">Reader positioned on the row.</param>
    /// <param name="index">Zero-based column.</param>
    /// <param name="time">Provider value.</param>
    /// <returns>A date, or the same date and time.</returns>
    private static object Date(IDataRecord reader, int index, DateTime time) =>
        reader.GetDataTypeName(index).Equals("date", StringComparison.OrdinalIgnoreCase) ? DateOnly.FromDateTime(time) : time;

    /// <summary>Reports whether a number uses so many digits that others can be missing.</summary>
    /// <param name="number">Number.</param>
    /// <returns>Whether its last digit can be rounded.</returns>
    private static bool IsFull(decimal number)
    {
        Span<int> parts = stackalloc int[NumberParts];
        _ = decimal.GetBits(number, parts);
        return parts[HighestPart] != 0 || number.Scale == MaximumScale;
    }

    /// <summary>Selects the exact form of a number that can be rounded.</summary>
    /// <param name="number">Number.</param>
    /// <param name="text">Digits of the server.</param>
    /// <returns>The same number when it has all digits, otherwise another exact number or the text.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static object Wide(decimal number, string text) => number.ToString(CultureInfo.InvariantCulture) == text ? number : Number(text);

    /// <summary>Keeps a wide number numeric when possible.</summary>
    /// <param name="text">Digits.</param>
    /// <returns>An exact number, or the text.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static object Number(string text) => ExactDecimal.TryParse(text, out var number) ? number : text;
}
