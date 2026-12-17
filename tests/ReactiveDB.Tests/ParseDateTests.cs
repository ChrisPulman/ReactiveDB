// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks invariant SQL timestamp parsing.</summary>
public sealed class ParseDateTests
{
    /// <summary>Parses supported date and clock layouts.</summary>
    /// <param name="input">Text.</param>
    /// <param name="format">Layout.</param>
    /// <param name="expected">Expected timestamp.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("2024-02-29", "%Y-%m-%d", "2024-02-29")]
    [Arguments("29/Feb/2024 12:34:56.123456", "%d/%b/%Y %H:%M:%S.%f", "2024-02-29 12:34:56.123456")]
    [Arguments("2024-2-9", "%Y-%-m-%-d", "2024-02-09")]
    [Arguments("12:34:56", "%T", "1900-01-01 12:34:56")]
    [Arguments("1:2:3", "%-H:%-M:%-S", "1900-01-01 01:02:03")]
    [Arguments("1PM", "%-I%p", "1900-01-01 13:00:00")]
    [Arguments("68-01-01", "%y-%m-%d", "2068-01-01")]
    [Arguments("69-01-01", "%y-%m-%d", "1969-01-01")]
    [Arguments("20240229123456.123456789", "%Y%m%d%H%M%S.%n", "2024-02-29 12:34:56.1234567")]
    [Arguments("2024-01-01 %n", "%Y-%m-%d %%n", "2024-01-01")]
    [Arguments("2024-02-29 01:02:03.123", "%c.%g", "2024-02-29 01:02:03.123")]
    [Arguments("2024-02-29 01:02:03 PM", "%Y-%m-%d %I:%M:%S %p", "2024-02-29 13:02:03")]
    public async Task Layout(string input, string format, string expected)
    {
        var sql = $"SELECT strptime('{input}','{format}') AS v FROM range(2)";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        var value = DateTime.Parse(expected, System.Globalization.CultureInfo.InvariantCulture);
        foreach (var row in rows)
        {
            await Assert.That(row["v"]).IsEqualTo(value);
        }
    }

    /// <summary>Tries ordered formats and propagates null input.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Lists()
    {
        var row = await new Database().Current.QuerySql(
            "SELECT strptime('29/02/2024',['%Y-%m-%d','%d/%m/%Y']) AS v",
            CancellationToken.None).SingleAsync();
        await Assert.That(row["v"]).IsEqualTo(DateTime.Parse("2024-02-29", System.Globalization.CultureInfo.InvariantCulture));
        await GroupingAssertions.CheckAsync(
            "SELECT try_strptime('bad','%Y-%m-%d'), try_strptime('bad',['%Y','%m']), strptime(NULL,'%Y'), strptime('2024',NULL)",
            [[null, null, null, null]]);
    }

    /// <summary>Reuses the two layouts of an alternating row expression.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Alternating()
    {
        var rows = await new Database().Current.QuerySql(
            "SELECT strptime(CASE WHEN i%2=0 THEN '2024-02-29' ELSE '29/02/2024' END, "
            + "CASE WHEN i%2=0 THEN '%Y-%m-%d' ELSE '%d/%m/%Y' END) AS d FROM range(4) t(i)",
            CancellationToken.None).ToArrayAsync();
        var expected = DateTime.Parse("2024-02-29", System.Globalization.CultureInfo.InvariantCulture);
        foreach (var row in rows)
        {
            await Assert.That(row["d"]).IsEqualTo(expected);
        }
    }

    /// <summary>Rejects malformed formats and strict data mismatches.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Invalid()
    {
        foreach (var sql in new[]
        {
            "SELECT strptime('2024')",
            "SELECT strptime(1,'%Y')",
            "SELECT strptime('bad','%Y')",
            "SELECT strptime('bad',['%Y','%m'])",
            "SELECT strptime('2024',[])",
            "SELECT strptime('2024',1)",
            "SELECT strptime('2024',[NULL])",
            "SELECT strptime('2024','%')",
            "SELECT strptime('2024','%-')",
            "SELECT strptime('2024','%-Y')",
            "SELECT strptime('2024','%-A')",
            "SELECT strptime('2024','%Q')",
            "SELECT strptime('2024','%n %Y')",
            "SELECT try_strptime('abc','%n')",
            "SELECT try_strptime('12345abc9','%n')",
        })
        {
            if (sql.Contains("try_strptime", StringComparison.Ordinal))
            {
                var row = await new Database().Current.QuerySql($"{sql} AS v", CancellationToken.None).SingleAsync();
                await Assert.That(row["v"]).IsNull();
            }
            else
            {
                await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync()).Throws<FormatException>();
            }
        }
    }
}
