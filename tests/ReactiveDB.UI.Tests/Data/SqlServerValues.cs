// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Tests.Data;

/// <summary>One value of every type that SQL Server has.</summary>
internal static class SqlServerValues
{
    /// <summary>Number and word that a flag accepts.</summary>
    private const string Flag = "1";

    /// <summary>Type that takes values of other types.</summary>
    private const string Variant = "sql_variant";

    /// <summary>Gets the types, a value in SQL and the text that a cell shows.</summary>
    internal static (string Type, string Value, string Text)[] All { get; } =
    [
        ("bit", Flag, "true"),
        ("tinyint", "255", "255"),
        ("bigint", "-9223372036854775808", "-9223372036854775808"),
        ("decimal(38,10)", "-1234567890123456789012345678.0123456789", "-1234567890123456789012345678.0123456789"),
        ("money", "-922337203685477.5808", "-922337203685477.5808"),
        ("smallmoney", "12.5", "12.5000"),
        ("real", "0.1", "0.1"),
        ("float", "0.1", "0.1"),
        ("char(3)", "'ab'", "ab "),
        ("varchar(20)", "'it''s'", "it's"),
        ("nchar(3)", "N'é'", "é  "),
        ("nvarchar(20)", "N'日本 😀'", "日本 😀"),
        ("nvarchar(max)", "N'100% [a]_'", "100% [a]_"),
        ("varchar(max)", "'long'", "long"),
        ("text", "'old'", "old"),
        ("ntext", "N'old é'", "old é"),
        ("xml", "N'<a b=\"1\">é</a>'", "<a b=\"1\">é</a>"),
        ("binary(3)", "0x00FF10", "0x00FF10"),
        ("varbinary(20)", "0x00FF", "0x00FF"),
        ("varbinary(max)", "0x01", "0x01"),
        ("image", "0x02", "0x02"),
        ("uniqueidentifier", "'123e4567-e89b-12d3-a456-426614174000'", "123e4567-e89b-12d3-a456-426614174000"),
        ("date", "'0001-01-01'", "0001-01-01"),
        ("time(7)", "'23:59:59.1234567'", "23:59:59.1234567"),
        ("datetime2(7)", "'9999-12-31T23:59:59.9999999'", "9999-12-31 23:59:59.9999999"),
        ("datetime2(0)", "'2026-01-31T10:00:00'", "2026-01-31 10:00:00"),
        ("datetime", "'2026-01-31T10:00:00.997'", "2026-01-31 10:00:00.997"),
        ("smalldatetime", "'2026-01-31T10:01:00'", "2026-01-31 10:01:00"),
        ("datetimeoffset(7)", "'2026-01-31T10:00:00.1234567+02:00'", "2026-01-31 10:00:00.1234567+02:00"),
        ("hierarchyid", "'/1/2.1/'", "/1/2.1/"),
        ("geography", "geography::Point(48.5, 2.25, 4326)", "POINT (2.25 48.5)"),
        ("geometry", "geometry::STGeomFromText('LINESTRING(0 0, 1.5 2)', 0)", "LINESTRING (0 0, 1.5 2)"),
        ("geometry", "geometry::STGeomFromText('POINT(1 2.5)', 27700)", "SRID=27700;POINT (1 2.5)"),
        ("geography", "geography::Point(48.5, 2.25, 4269)", "SRID=4269;POINT (2.25 48.5)"),
        (Variant, "N'any'", "any"),
        (Variant, "CAST(7 AS int)", "7"),
        (Variant, "CAST(0x01FF AS varbinary(10))", "0x01FF"),
        (Variant, "CAST('123e4567-e89b-12d3-a456-426614174000' AS uniqueidentifier)", "123e4567-e89b-12d3-a456-426614174000"),
        (Variant, "CAST(1 AS bit)", "true"),
        (Variant, "CAST(1.50 AS decimal(5,2))", "1.50"),
        (Variant, "CAST('2026-01-31T10:00:00' AS datetime2(0))", "2026-01-31 10:00:00"),
    ];

    /// <summary>Names the column of a type.</summary>
    /// <param name="index">Position of the type.</param>
    /// <returns>Column name.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static string Name(int index) => $"c{index}";

    /// <summary>Writes the statements that create a table with a column for each type, a row of values and a row without values.</summary>
    /// <param name="table">Name of the table.</param>
    /// <returns>The script.</returns>
    internal static string Create(string table)
    {
        var columns = Array.ConvertAll([.. All.Index()], static value => $"{Name(value.Index)} {value.Item.Type}");
        var values = Array.ConvertAll(All, static value => value.Value);
        return $"CREATE TABLE {table} (id int PRIMARY KEY, {string.Join(", ", columns)}); INSERT INTO {table} VALUES (1, {string.Join(", ", values)}); INSERT INTO {table} (id) VALUES (2)";
    }
}
