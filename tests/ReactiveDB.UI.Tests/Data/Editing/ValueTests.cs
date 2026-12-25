// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Editing;

namespace ReactiveDB.UI.Tests.Data.Editing;

/// <summary>Tests the conversion between typed text and stored values.</summary>
public sealed class ValueTests
{
    /// <summary>Name of the ReactiveDB adapter.</summary>
    private const string Native = "ReactiveDB";

    /// <summary>Name of the PostgreSQL adapter.</summary>
    private const string PostgreSql = "PostgreSQL";

    /// <summary>Name of the MySQL adapter.</summary>
    private const string MySql = "MySQL";

    /// <summary>Name of the SQLite adapter.</summary>
    private const string Sqlite = "SQLite";

    /// <summary>Name of the SQL Server adapter.</summary>
    private const string SqlServer = "SQL Server";

    /// <summary>Text becomes the CLR value that the column stores.</summary>
    /// <param name="adapter">Adapter name.</param>
    /// <param name="type">Declared type.</param>
    /// <param name="culture">Culture of the person who types.</param>
    /// <param name="text">Typed text.</param>
    /// <param name="expected">CLR type and formatted value.</param>
    /// <returns>Completion of the test.</returns>
    [Test]
    [Arguments(Native, "INTEGER", "en-US", "1,234", "Int32 1234")]
    [Arguments(Native, "INTEGER", "de-DE", "1.234", "Int32 1234")]
    [Arguments(Native, "INTEGER", "en-US", " -5.00 ", "Int32 -5")]
    [Arguments(Native, "HUGEINT", "en-US", "170141183460469231731687303715884105727", "Int128 170141183460469231731687303715884105727")]
    [Arguments(Native, "UTINYINT", "en-US", "255", "Byte 255")]
    [Arguments(Native, "DECIMAL(10,2)", "de-DE", "1.234,5", "Decimal 1234.5")]
    [Arguments(Native, "DECIMAL(10,2)", "de-DE", "1234.5", "Decimal 1234.5")]
    [Arguments(Native, "DECIMAL(10,2)", "fr-FR", "1 234,50", "Decimal 1234.50")]
    [Arguments(Native, "DECIMAL(38,10)", "en-US", "1234567890123456789012345678.1234567891", "String 1234567890123456789012345678.1234567891")]
    [Arguments(Native, "DOUBLE", "en-US", "1e300", "Double 1E+300")]
    [Arguments(Native, "FLOAT", "en-US", "0.1", "Single 0.1")]
    [Arguments(Native, "BOOLEAN", "en-US", "Yes", "Boolean true")]
    [Arguments(Native, "BOOLEAN", "en-US", "0", "Boolean false")]
    [Arguments(Native, "DATE", "en-US", "2/1/2026", "DateOnly 2026-02-01")]
    [Arguments(Native, "DATE", "de-DE", "2.1.2026", "DateOnly 2026-01-02")]
    [Arguments(Native, "DATE", "de-DE", "2026-02-01", "DateOnly 2026-02-01")]
    [Arguments(Native, "TIME", "en-US", "2:30 PM", "TimeOnly 14:30:00")]
    [Arguments(Native, "TIMESTAMP", "en-US", "2026-01-31T14:30:15.25", "DateTime 2026-01-31 14:30:15.25")]
    [Arguments(Native, "TIMESTAMP", "de-DE", "31.1.2026 14:30", "DateTime 2026-01-31 14:30:00")]
    [Arguments(Native, "TIMESTAMPTZ", "en-US", "2026-01-31 14:30:00+02", "DateTimeOffset 2026-01-31 14:30:00+02:00")]
    [Arguments(Native, "UUID", "en-US", "123E4567-E89B-12D3-A456-426614174000", "Guid 123e4567-e89b-12d3-a456-426614174000")]
    [Arguments(Native, "BLOB", "en-US", "0x41 42 ff", "Byte[] 0x4142FF")]
    [Arguments(Native, "VARCHAR", "en-US", " as typed ", "String  as typed ")]
    [Arguments(Native, "JSON", "en-US", "{\"a\": 1}", "String {\"a\": 1}")]
    [Arguments(Native, "TIMESTAMP_NS", "en-US", "2026-01-31 14:30:00.123456789", "String 2026-01-31 14:30:00.123456789")]
    [Arguments(PostgreSql, "timestamp with time zone", "en-US", "2026-01-31 14:30:00+02:00", "DateTime 2026-01-31 12:30:00")]
    [Arguments(PostgreSql, "timestamp(3) with time zone", "en-US", "2026-01-31 14:30:00", "DateTime 2026-01-31 14:30:00")]
    [Arguments(PostgreSql, "numeric", "en-US", "0.5", "Decimal 0.5")]
    [Arguments(PostgreSql, "numeric", "en-US", "-123456789012345678901234567890.5", "String -123456789012345678901234567890.5")]
    [Arguments(MySql, "decimal(40,10)", "de-DE", "123456789012345678901234567890,5", "String 123456789012345678901234567890.5")]
    [Arguments(PostgreSql, "integer[]", "en-US", "{1,2}", "String {1,2}")]
    [Arguments(PostgreSql, "inet", "en-US", "10.0.0.1", "String 10.0.0.1")]
    [Arguments(PostgreSql, "character varying(20)", "en-US", "é", "String é")]
    [Arguments(MySql, "tinyint(1)", "en-US", "true", "Boolean true")]
    [Arguments(MySql, "int(10) unsigned", "en-US", "4294967295", "UInt32 4294967295")]
    [Arguments(MySql, "enum('small','it''s, big')", "en-US", "IT'S, BIG", "String it's, big")]
    [Arguments(MySql, "time(6)", "en-US", "-25:30:15.5", "TimeSpan -1 day -01:30:15.5")]
    [Arguments(MySql, "date", "en-US", "2026-01-31", "DateTime 2026-01-31")]
    [Arguments(MySql, "bit(8)", "en-US", "255", "UInt64 255")]
    [Arguments(MySql, "char(36)", "en-US", "{123e4567-e89b-12d3-a456-426614174000}", "Guid 123e4567-e89b-12d3-a456-426614174000")]
    [Arguments(Sqlite, "INTEGER", "en-US", "9007199254740993", "Int64 9007199254740993")]
    [Arguments(Sqlite, "DATETIME", "en-US", "2026-01-31T14:30:00", "String 2026-01-31T14:30:00")]
    [Arguments(Sqlite, "DATETIME", "de-DE", "31.1.2026 14:30", "String 2026-01-31 14:30:00")]
    [Arguments(Sqlite, "DATE", "en-US", "1769870000", "Int64 1769870000")]
    [Arguments(Sqlite, "BOOLEAN", "en-US", "true", "Int64 1")]
    [Arguments(Sqlite, "DECIMAL(10,2)", "en-US", "1.5", "Double 1.5")]
    [Arguments(Sqlite, "", "en-US", "7", "Int64 7")]
    [Arguments(Sqlite, "", "en-US", "abc", "String abc")]
    [Arguments(Sqlite, "BLOB", "en-US", "0x00FF", "Byte[] 0x00FF")]
    public async Task TextBecomesTypedValue(string adapter, string type, string culture, string text, string expected)
    {
        var parsed = ValueParser.Parse(text, Format(adapter, type), null, CultureInfo.GetCultureInfo(culture));
        await Assert.That(parsed.Error).IsNull();
        await Assert.That($"{parsed.Value!.GetType().Name} {CellText.Format(parsed.Value)}").IsEqualTo(expected);
    }

    /// <summary>Text becomes the CLR value that a column of SQL Server stores.</summary>
    /// <param name="type">Declared type.</param>
    /// <param name="culture">Culture of the person who types.</param>
    /// <param name="text">Typed text.</param>
    /// <param name="expected">CLR type and formatted value.</param>
    /// <returns>Completion of the test.</returns>
    [Test]
    [Arguments("datetimeoffset(7)", "en-US", "2026-01-31 14:30:00Z", "DateTimeOffset 2026-01-31 14:30:00+00:00")]
    [Arguments("money", "en-US", "12.3456", "Decimal 12.3456")]
    [Arguments("bit", "en-US", "off", "Boolean false")]
    [Arguments("tinyint", "en-US", "255", "Byte 255")]
    [Arguments("decimal(38,10)", "de-DE", "1234567890123456789012345678,0123456789", "String 1234567890123456789012345678.0123456789")]
    [Arguments("datetime2(7)", "en-US", "2026-01-31 14:30:15.1234567", "DateTime 2026-01-31 14:30:15.1234567")]
    [Arguments("date", "en-US", "2026-01-31", "DateTime 2026-01-31")]
    [Arguments("time(7)", "en-US", "14:30", "TimeSpan 14:30:00")]
    [Arguments("uniqueidentifier", "en-US", "{123e4567-e89b-12d3-a456-426614174000}", "Guid 123e4567-e89b-12d3-a456-426614174000")]
    [Arguments("varbinary(max)", "en-US", "0x00ff", "Byte[] 0x00FF")]
    [Arguments("xml", "en-US", "<a/>", "String <a/>")]
    [Arguments("hierarchyid", "en-US", "/1/2.1/", "String /1/2.1/")]
    [Arguments("geography", "en-US", "POINT (2.25 48.5)", "String POINT (2.25 48.5)")]
    [Arguments("sql_variant", "en-US", "a", "String a")]
    [Arguments("sql_variant", "en-US", "1,234", "Int64 1234")]
    [Arguments("sql_variant", "de-DE", "1,50", "Decimal 1.50")]
    [Arguments("sql_variant", "en-US", "1E3", "Double 1000")]
    [Arguments("sql_variant", "en-US", "true", "Boolean true")]
    [Arguments("sql_variant", "en-US", "0x01FF", "Byte[] 0x01FF")]
    [Arguments("sql_variant", "de-DE", "2026-01-31", "DateOnly 2026-01-31")]
    [Arguments("sql_variant", "en-US", "2026-01-31 14:30", "DateTime 2026-01-31 14:30:00")]
    [Arguments("sql_variant", "en-US", "2026-13-31", "String 2026-13-31")]
    [Arguments("sql_variant", "en-US", "123e4567-e89b-12d3-a456-426614174000", "Guid 123e4567-e89b-12d3-a456-426614174000")]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task TextBecomesServerValue(string type, string culture, string text, string expected) => TextBecomesTypedValue(SqlServer, type, culture, text, expected);

    /// <summary>Text that a column cannot store is rejected with a message that says what to type.</summary>
    /// <param name="adapter">Adapter name.</param>
    /// <param name="type">Declared type.</param>
    /// <param name="culture">Culture of the person who types.</param>
    /// <param name="text">Typed text.</param>
    /// <param name="expected">Message.</param>
    /// <returns>Completion of the test.</returns>
    [Test]
    [Arguments(Native, "INTEGER", "en-US", "abc", "Enter a whole number from -2,147,483,648 to 2,147,483,647.")]
    [Arguments(Native, "INTEGER", "en-US", "1,5", "Enter a whole number from -2,147,483,648 to 2,147,483,647.")]
    [Arguments(Native, "SMALLINT", "en-US", "40000", "Enter a whole number from -32,768 to 32,767.")]
    [Arguments(Native, "INTEGER", "en-US", " ", "Enter a value, or set the cell to NULL.")]
    [Arguments(Native, "DECIMAL(5,2)", "en-US", "1.234", "Enter at most 2 digits after the decimal separator.")]
    [Arguments(Native, "DECIMAL(5,2)", "en-US", "12345", "The number is too large. Enter at most 3 digits before the decimal separator.")]
    [Arguments(Native, "DECIMAL(5,2)", "en-US", "123456789012345678901234567890", "The number is too large. Enter at most 3 digits before the decimal separator.")]
    [Arguments(Native, "DECIMAL(5,2)", "en-US", "NaN", "Enter a number, such as 1234.5.")]
    [Arguments(Native, "DOUBLE", "de-DE", "x", "Enter a number, such as 1234,5.")]
    [Arguments(Native, "FLOAT", "en-US", "1e300", "The number is too large for this column.")]
    [Arguments(Native, "DATE", "en-US", "31.31.2026", "Enter a date, such as 2026-01-31.")]
    [Arguments(Native, "DATE", "en-US", "5", "Enter a date, such as 2026-01-31.")]
    [Arguments(Native, "DATE", "en-US", "2026-01-31 10:00", "This column stores no time. Enter only a date, such as 2026-01-31.")]
    [Arguments(Native, "TIMESTAMP", "en-US", "2026-01-31 10:00+01:00", "This column stores no time zone. Remove the offset.")]
    [Arguments(Native, "TIMESTAMP", "en-US", "14:30", "Enter a date and time, such as 2026-01-31 14:30:00.")]
    [Arguments(Native, "TIME", "en-US", "25:00", "Enter a time, such as 14:30:00.")]
    [Arguments(Native, "BLOB", "en-US", "0x4", "Enter pairs of hexadecimal digits, such as 0x4142.")]
    [Arguments(Native, "UUID", "en-US", "123", "Enter a UUID, such as 123e4567-e89b-12d3-a456-426614174000.")]
    [Arguments(Native, "BOOLEAN", "en-US", "maybe", "Enter true or false.")]
    [Arguments(Native, "JSON", "en-US", "{a}", "This is not valid JSON. Look at line 1, position 2.")]
    [Arguments(Native, "INTEGER[]", "en-US", "5", "Enter JSON, such as [1, 2] or {\"name\": \"value\"}.")]
    [Arguments(Native, "UNION(a INTEGER)", "en-US", "5", "Values of this type cannot be typed here. Change them with SQL.")]
    [Arguments(PostgreSql, "character varying(3)", "en-US", "four", "The text has 4 characters. Enter at most 3.")]
    [Arguments(MySql, "varbinary(1)", "en-US", "0x4142", "The value has 2 bytes. Enter at most 1.")]
    [Arguments(MySql, "enum('a','b')", "en-US", "c", "Enter one of these values: a, b.")]
    [Arguments(MySql, "decimal(3,0)", "en-US", "1.5", "Enter a number without decimals.")]
    [Arguments(SqlServer, "time(7)", "en-US", "25:00", "Enter a time, such as 14:30:00.")]
    [Arguments(SqlServer, "tinyint", "en-US", "-1", "Enter a whole number from 0 to 255.")]
    [Arguments(SqlServer, "nvarchar(3)", "en-US", "four", "The text has 4 characters. Enter at most 3.")]
    [Arguments(SqlServer, "varbinary(1)", "en-US", "0x4142", "The value has 2 bytes. Enter at most 1.")]
    [Arguments(SqlServer, "smallmoney", "en-US", "1.23456", "Enter at most 4 digits after the decimal separator.")]
    [Arguments(SqlServer, "rowversion", "en-US", "1", "Values of this type cannot be typed here. Change them with SQL.")]
    public async Task InvalidTextIsExplained(string adapter, string type, string culture, string text, string expected)
    {
        var parsed = ValueParser.Parse(text, Format(adapter, type), null, CultureInfo.GetCultureInfo(culture));
        await Assert.That(parsed.Error).IsEqualTo(expected);
        await Assert.That(parsed.IsValid).IsFalse();
    }

    /// <summary>The text offered for editing is read back to the same value in every culture.</summary>
    /// <param name="adapter">Adapter name.</param>
    /// <param name="type">Declared type.</param>
    /// <param name="text">Text of the first value.</param>
    /// <param name="edited">Text offered for editing.</param>
    /// <returns>Completion of the test.</returns>
    [Test]
    [Arguments(Native, "TIMESTAMP", "2026-01-31", "2026-01-31 00:00:00")]
    [Arguments(Native, "TIMESTAMP", "2026-01-31 10:11:12.1234567", "2026-01-31 10:11:12.1234567")]
    [Arguments(Native, "TIMESTAMPTZ", "2026-01-31 00:00:00-05:30", "2026-01-31 00:00:00-05:30")]
    [Arguments(PostgreSql, "timestamp with time zone", "2026-01-31", "2026-01-31 00:00:00+00:00")]
    [Arguments(Native, "DATE", "2026-01-31", "2026-01-31")]
    [Arguments(MySql, "date", "2026-01-31", "2026-01-31")]
    [Arguments(MySql, "time", "-100:00:01", "-100:00:01")]
    [Arguments(SqlServer, "date", "2026-01-31", "2026-01-31")]
    [Arguments(SqlServer, "time(7)", "23:59:59.1234567", "23:59:59.1234567")]
    [Arguments(SqlServer, "datetimeoffset(7)", "2026-01-31 00:00:00.5-05:30", "2026-01-31 00:00:00.5-05:30")]
    [Arguments(SqlServer, "money", "1234.5678", "1234.5678")]
    [Arguments(Native, "TIME", "00:00", "00:00:00")]
    [Arguments(Native, "DECIMAL(10,2)", "1234.50", "1234.50")]
    [Arguments(Native, "DOUBLE", "0.1", "0.1")]
    [Arguments(Native, "BLOB", "0x", "0x")]
    [Arguments(Native, "BLOB", "0x00FF10", "0x00FF10")]
    [Arguments(Native, "INTEGER[]", "[1, null, 3]", "[1,null,3]")]
    [Arguments(Native, "STRUCT(a INTEGER, b VARCHAR)", "{\"a\": 1, \"b\": \"é\"}", "{\"a\":1,\"b\":\"é\"}")]
    [Arguments(Native, "BOOLEAN", "true", "true")]
    [Arguments(Native, "VARCHAR", "line 1\nline 2", "line 1\nline 2")]
    public async Task EditTextRoundTrips(string adapter, string type, string text, string edited)
    {
        var format = Format(adapter, type);
        var value = ValueParser.Parse(text, format, null, CultureInfo.InvariantCulture).Value;
        await Assert.That(ValueText.For(value, format)).IsEqualTo(edited);
        foreach (var name in new[] { "en-US", "de-DE", "fr-FR", "ar-SA", "th-TH", "de-CH" })
        {
            var again = ValueParser.Parse(edited, format, value, CultureInfo.GetCultureInfo(name));
            await Assert.That(again.Error).IsNull();
            await Assert.That(ValueComparer.Same(again.Value, value)).IsTrue();
        }
    }

    /// <summary>A long value that a small preview would cut is offered completely.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    public async Task EditTextIsComplete()
    {
        const int Length = 100_000;
        await Assert.That(ValueText.For(new string('x', Length), Format(Native, "VARCHAR")).Length).IsEqualTo(Length);
        await Assert.That(ValueText.For(new byte[Length], Format(Native, "BLOB")).Length).IsEqualTo("0x".Length + Length + Length);
        await Assert.That(ValueText.For(null, Format(Native, "VARCHAR"))).IsEmpty();
    }

    /// <summary>Values are compared by content, and an interval of one month differs from thirty days.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    public async Task ValuesCompareByContent()
    {
        await using var source = await NativeSource.OpenAsync(false, "CREATE TABLE v (a INTERVAL, b INTERVAL, c INTEGER[], d INTEGER[], e BLOB, f BLOB, g STRUCT(x INTEGER), h STRUCT(x INTEGER))");
        _ = await source.ExecuteAsync("INSERT INTO v VALUES (INTERVAL 1 MONTH, INTERVAL 30 DAY, [1, 2], [1, 2], 'ab', 'ab', {'x': 1}, {'x': 1})");
        await foreach (var row in source.Current.QuerySql("SELECT * FROM v", CancellationToken.None))
        {
            await Assert.That(ValueComparer.Same(row["a"], row["b"])).IsFalse();
            foreach (var (left, right) in new[] { ("c", "d"), ("e", "f"), ("g", "h") })
            {
                await Assert.That(ValueComparer.Same(row[left], row[right])).IsTrue();
                await Assert.That(ValueComparer.Hash(row[left])).IsEqualTo(ValueComparer.Hash(row[right]));
            }
        }

        await Assert.That(ValueComparer.Same(1, 1L)).IsTrue();
        await Assert.That(ValueComparer.Hash(1)).IsEqualTo(ValueComparer.Hash(decimal.One));
        await Assert.That(ValueComparer.Same("1", 1)).IsFalse();
        await Assert.That(ValueComparer.Equivalent("1", 1)).IsTrue();
        await Assert.That(ValueComparer.Equivalent("0001-01-01 00:00:00", DateOnly.MinValue)).IsTrue();
        await Assert.That(ValueComparer.Equivalent(true, 1L)).IsTrue();
        await Assert.That(ValueComparer.Same(null, string.Empty)).IsFalse();
    }

    /// <summary>Finds the rules for a type.</summary>
    /// <param name="adapter">Adapter name.</param>
    /// <param name="type">Declared type.</param>
    /// <returns>The rules.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static ColumnFormat Format(string adapter, string type) => ColumnFormats.For(
        adapter switch
        {
            Sqlite => ProviderDialect.Sqlite,
            PostgreSql => ProviderDialect.PostgreSql,
            MySql => ProviderDialect.MySql,
            SqlServer => ProviderDialect.SqlServer,
            _ => null,
        },
        type);
}
