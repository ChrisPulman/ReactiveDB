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
        _ = await SessionReader.TextAsync(scope.Session, "INSERT INTO kinds VALUES (1, 2, 0.5, 'x', 'y', '2024-02-29', '12:34:56', '2024-02-29 12:34:56', 1.5)");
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
