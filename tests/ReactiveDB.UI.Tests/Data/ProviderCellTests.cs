// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;

namespace ReactiveDB.UI.Tests.Data;

/// <summary>Checks values that .NET types cannot hold. Every test ends at once when its server is not available.</summary>
public sealed class ProviderCellTests
{
    /// <summary>PostgreSQL values outside the CLR ranges read as the server writes them.</summary>
    /// <param name="sql">Expression.</param>
    /// <param name="expected">Expected text, or an empty string for the text of the server.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("12345678901234567890123456789012345678901234567890.123456789::numeric", "")]
    [Arguments("0.00000000000000000000000000000000000000000001::numeric", "")]
    [Arguments("-0.0001000200030004000500060007000800090010::numeric", "")]
    [Arguments("100000000000000000000000000000000000000::numeric", "")]
    [Arguments("(10::numeric ^ 60)::numeric(70,0)", "")]
    [Arguments("'NaN'::numeric", "")]
    [Arguments("'-Infinity'::numeric", "")]
    [Arguments("'infinity'::timestamp", "")]
    [Arguments("'-infinity'::date", "")]
    [Arguments("'infinity'::timestamptz", "")]
    [Arguments("'0044-03-15 BC'::date", "")]
    [Arguments("'10000-01-01'::date", "")]
    [Arguments("'294276-12-31 23:59:59.5'::timestamp", "")]
    [Arguments("'4713-01-01 12:00:00 BC'::timestamp", "")]
    [Arguments("'12000-02-29 01:02:03.000004+00'::timestamptz", "")]
    [Arguments("'24:00'::time", "")]
    [Arguments("'1 year 2 mons -3 days 04:05:06.7'::interval", "")]
    [Arguments("'1 day -01:00:00'::interval", "")]
    [Arguments("'36:00:00'::interval", "")]
    [Arguments("'0'::interval", "")]
    [Arguments("ARRAY[1, NULL, 3]", "[1, null, 3]")]
    [Arguments("ARRAY[[1, NULL], [3, 4]]", "[[1, null], [3, 4]]")]
    [Arguments("ARRAY['a', NULL]::varchar[]", "[\"a\", null]")]
    [Arguments("ARRAY['NaN', 1.50]::numeric[]", "[\"NaN\", 1.50]")]
    [Arguments("ARRAY[NULL, true]", "[null, true]")]
    [Arguments("ARRAY[]::int[]", "[]")]
    [Arguments("'2024-02-29'::date", "")]
    [Arguments("1.50::numeric", "")]
    [Arguments("'{\"a\": 1}'::jsonb", "")]
    [Arguments("NULL::int[]", "NULL")]
    [Arguments("'10.0.0.1/8'::inet", "")]
    [Arguments("'10.0.0.1'::inet", "10.0.0.1")]
    [Arguments("'10.0.0.0/8'::cidr", "")]
    [Arguments("'08:00:2b:01:02:03'::macaddr", "")]
    [Arguments("'10:11:12.5+02'::timetz", "")]
    [Arguments("'23:00:00-05:30'::timetz", "")]
    public async Task ReadsPostgreSqlValues(string sql, string expected)
    {
        await using var scope = await Servers.TryOpenAsync(Servers.PostgreSql);
        if (scope is null)
        {
            return;
        }

        await using var channel = scope.Session.OpenChannel();
        _ = await ChannelReader.RunAsync(channel, "SET timezone = 'UTC'");
        var text = expected.Length == 0 ? (await ChannelReader.RunAsync(channel, $"SELECT ({sql})::text AS a"))["a: ".Length..] : expected;
        await Assert.That(await ChannelReader.RunAsync(channel, $"SELECT {sql} AS a")).IsEqualTo($"a: {text}");
    }

    /// <summary>MySQL dates without a day, wide numbers and durations keep their digits.</summary>
    /// <param name="sql">Expression.</param>
    /// <param name="expected">Expected text.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("(SELECT d FROM days WHERE id = 1)", "0000-00-00")]
    [Arguments("(SELECT d FROM days WHERE id = 2)", "2024-02-29")]
    [Arguments("(SELECT d FROM days WHERE id = 3)", "2024-00-00")]
    [Arguments("CAST('2024-02-29 01:02:03.000004' AS DATETIME(6))", "2024-02-29 01:02:03.000004")]
    [Arguments("CAST('123456789012345678901234567890123456789012345678901234.5' AS DECIMAL(65,1))", "123456789012345678901234567890123456789012345678901234.5")]
    [Arguments("CAST('-1.50' AS DECIMAL(10,2))", "-1.50")]
    [Arguments("CAST('-1234567890123456789012345678.0123456789' AS DECIMAL(38,10))", "-1234567890123456789012345678.0123456789")]
    [Arguments("CAST('0.000000000000000000000000000001' AS DECIMAL(38,30))", "0.000000000000000000000000000001")]
    [Arguments("CAST('12345678901234567890.123' AS DECIMAL(38,3))", "12345678901234567890.123")]
    [Arguments("CAST('12:34:56' AS TIME)", "12:34:56")]
    [Arguments("CAST('-100:00:01.5' AS TIME(1))", "-100:00:01.5")]
    [Arguments("CAST('800:00:00' AS TIME)", "800:00:00")]
    [Arguments("18446744073709551615", "18446744073709551615")]
    public async Task ReadsMySqlValues(string sql, string expected)
    {
        await using var scope = await Servers.TryOpenAsync(Servers.MySql);
        if (scope is null)
        {
            return;
        }

        await using var channel = scope.Session.OpenChannel();
        _ = await ChannelReader.RunAsync(channel, "SET sql_mode = ''; CREATE TABLE days(id INT, d DATE); INSERT INTO days VALUES (1, '0000-00-00'), (2, '2024-02-29'), (3, '2024-00-00')");
        await Assert.That(await ChannelReader.RunAsync(channel, $"SELECT {sql} AS a")).IsEqualTo($"a: {expected}");
    }

    /// <summary>SQL Server values that have no .NET type of their own, or more digits than one, read as the server writes them.</summary>
    /// <param name="sql">Expression.</param>
    /// <param name="expected">Expected text, or an empty string for the text of the server.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("CAST('2024-02-29 23:59:59.1234567' AS datetime2(7))", "2024-02-29 23:59:59.1234567")]
    [Arguments("CAST('0001-01-01' AS datetime2(0))", "0001-01-01")]
    [Arguments("CAST('9999-12-31 23:59:59.9999999' AS datetime2(7))", "9999-12-31 23:59:59.9999999")]
    [Arguments("CAST('2024-02-29 23:59:59.997' AS datetime)", "2024-02-29 23:59:59.997")]
    [Arguments("CAST('2024-02-29 23:59' AS smalldatetime)", "2024-02-29 23:59:00")]
    [Arguments("CAST('2024-02-29 23:59:59.1234567 +05:30' AS datetimeoffset(7))", "2024-02-29 23:59:59.1234567+05:30")]
    [Arguments("CAST('23:59:59.1234567' AS time(7))", "23:59:59.1234567")]
    [Arguments("CAST('2024-02-29' AS date)", "2024-02-29")]
    [Arguments("CAST(-922337203685477.5808 AS money)", "-922337203685477.5808")]
    [Arguments("CAST(214748.3647 AS smallmoney)", "214748.3647")]
    [Arguments("CAST('9999999999999999999999999999.0123456789' AS decimal(38,10))", "9999999999999999999999999999.0123456789")]
    [Arguments("CAST('-1.50' AS decimal(38,10))", "-1.5000000000")]
    [Arguments("CAST('99999999999999999999999999999999999999' AS decimal(38,0))", "99999999999999999999999999999999999999")]
    [Arguments("CAST('0.00000000000000000000000000000000000001' AS decimal(38,38))", "0.00000000000000000000000000000000000001")]
    [Arguments("CAST(NULL AS decimal(38,10))", "NULL")]
    [Arguments("CAST('0E984725-C51C-4BF4-9960-E1C80E27ABA0' AS uniqueidentifier)", "0e984725-c51c-4bf4-9960-e1c80e27aba0")]
    [Arguments("CAST('<a b=\"1\"><c/>text</a>' AS xml)", "<a b=\"1\"><c />text</a>")]
    [Arguments("CAST('/1/3.5/' AS hierarchyid)", "/1/3.5/")]
    [Arguments("CAST('/' AS hierarchyid)", "/")]
    [Arguments("CAST('/-1.5/0.1/8/16/80/1104/5200/4294972496/' AS hierarchyid)", "/-1.5/0.1/8/16/80/1104/5200/4294972496/")]
    [Arguments("CAST('/-9/-73/-4169/-4294971465/7.79.1103.5199/' AS hierarchyid)", "/-9/-73/-4169/-4294971465/7.79.1103.5199/")]
    [Arguments("CAST(NULL AS hierarchyid)", "NULL")]
    [Arguments("geography::Point(47.5, 8.25, 4326)", "POINT (8.25 47.5)")]
    [Arguments("geometry::STGeomFromText('LINESTRING (0 0, 1 1.5)', 0)", "LINESTRING (0 0, 1 1.5)")]
    [Arguments("geography::STGeomFromText('FULLGLOBE', 4326)", "FULLGLOBE")]
    [Arguments("geography::Point(-0.00001, 100, 4267)", "SRID=4267;POINT (100 -1E-05)")]
    [Arguments("geometry::STGeomFromText('POINT (1 2 NULL 4)', 7)", "SRID=7;POINT (1 2 NULL 4)")]
    [Arguments("geometry::STGeomFromText('LINESTRING (1 2 3, 4 5 NULL, 6 7 8)', 0)", "LINESTRING (1 2 3, 4 5, 6 7 8)")]
    [Arguments("geometry::STGeomFromText('POINT EMPTY', 0)", "POINT EMPTY")]
    [Arguments("geometry::STGeomFromText('MULTIPOINT ((1 2), EMPTY)', 0)", "MULTIPOINT ((1 2), EMPTY)")]
    [Arguments("geometry::STGeomFromText('MULTIPOLYGON (((0 0, 1 0, 1 1, 0 0)), ((5 5, 9 5, 9 9, 5 5), (6 5.5, 7 5.5, 7 6, 6 5.5)))', 0)", "")]
    [Arguments("geometry::STGeomFromText('GEOMETRYCOLLECTION (POINT (1 2), GEOMETRYCOLLECTION (LINESTRING (0 0, 1 1), POINT (3 4)), POLYGON EMPTY)', 0)", "")]
    [Arguments("geometry::STGeomFromText('CURVEPOLYGON (CIRCULARSTRING (0 0, 1 1, 2 0, 1 -1, 0 0), (0.9 0, 1 0, 1 0.1, 0.9 0))', 0)", "")]
    [Arguments("CAST(CAST('2024-02-29' AS date) AS sql_variant)", "2024-02-29")]
    [Arguments("CAST(CAST(1.50 AS decimal(5,2)) AS sql_variant)", "1.50")]
    [Arguments("CAST(N'a' AS sql_variant)", "a")]
    [Arguments("CAST(NULL AS sql_variant)", "NULL")]
    [Arguments("CAST(255 AS tinyint)", "255")]
    [Arguments("CAST(1 AS bit)", "true")]
    public async Task ReadsSqlServerValues(string sql, string expected)
    {
        await using var scope = await Servers.TryOpenAsync(Servers.SqlServer);
        if (scope is null)
        {
            return;
        }

        await using var channel = scope.Session.OpenChannel();
        var text = expected.Length == 0 ? await SessionReader.TextAsync(scope.Session, $"SELECT {sql}.ToString() AS a") : expected;
        await Assert.That(await ChannelReader.RunAsync(channel, $"SELECT {sql} AS a")).IsEqualTo($"a: {text}");
        await Assert.That(await SessionReader.TextAsync(scope.Session, $"SELECT {sql} AS a")).IsEqualTo(text);
    }

    /// <summary>A shape made of lines and arcs has no short text, so its bytes are kept.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task KeepsBytesOfMixedCurves()
    {
        await using var scope = await Servers.TryOpenAsync(Servers.SqlServer);
        if (scope is null)
        {
            return;
        }

        const string curve = "geometry::STGeomFromText('COMPOUNDCURVE (CIRCULARSTRING (0 0, 1 1, 2 0), (2 0, 3 0))', 0)";
        var stored = await SessionReader.TextAsync(scope.Session, $"SELECT CAST({curve} AS varbinary(max)) AS a");
        await Assert.That(await SessionReader.TextAsync(scope.Session, $"SELECT {curve} AS a")).IsEqualTo(stored);
    }

    /// <summary>Ordinary values keep their .NET type, so that they sort, export and copy as what they are.</summary>
    /// <param name="adapter">Adapter name.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodDataSource(typeof(Servers), nameof(Servers.Remote))]
    public async Task KeepsTypes(string adapter)
    {
        await using var scope = await Servers.TryOpenAsync(adapter);
        if (scope is null)
        {
            return;
        }

        var types = scope.Dialect.Types;
        var columns = $"a {types.Integer}, b {types.Long}, c {types.Double}, d {types.Text}, e {types.Binary}, f {types.Date}, g {types.Time}, h {types.Timestamp}, i {types.Decimal}";
        _ = await SessionReader.TextAsync(scope.Session, $"CREATE TABLE kinds({columns})");
        var bytes = adapter is Servers.SqlServer ? "0x79" : "'y'";
        _ = await SessionReader.TextAsync(scope.Session, $"INSERT INTO kinds VALUES (1, 2, 0.5, 'x', {bytes}, '2024-02-29', '12:34:56', '2024-02-29 12:34:56', 1.5)");
        await foreach (var row in scope.Session.RowsAsync("SELECT * FROM kinds", null, CancellationToken.None))
        {
            var names = string.Join(',', Array.ConvertAll(row, static value => value!.GetType().Name));
            await Assert.That(names).IsEqualTo("Int32,Int64,Double,String,Byte[],DateOnly,TimeOnly,DateTime,Decimal");
        }
    }

    /// <summary>A value of a type that nobody can read asks for a conversion instead of ending without an explanation.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ExplainsUnreadableValue()
    {
        await using var scope = await Servers.TryOpenAsync(Servers.PostgreSql);
        if (scope is null)
        {
            return;
        }

        await using var channel = scope.Session.OpenChannel();
        _ = await ChannelReader.RunAsync(channel, "CREATE TYPE pair AS (a INTEGER, b TEXT); CREATE TEMPORARY TABLE kept(id INTEGER)");
        var error = await Assert.That(() => ChannelReader.RunAsync(channel, "SELECT ROW(1, 'x')::pair AS value")).Throws<FormatException>();
        await Assert.That(error!.Message).Contains("'value'");
        await Assert.That(error.Message).Contains("CAST");
        await Assert.That(await ChannelReader.RunAsync(channel, "SELECT (ROW(1, 'x')::pair)::text AS value; SELECT count(*) AS n FROM kept")).IsEqualTo("value: (1,x)\nn: 0");
    }
}
