// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks accepted aliases against each canonical calendar field.</summary>
public sealed class DateAliasTests
{
    /// <summary>Uses aliases in scalar extraction, standard extraction and truncation.</summary>
    /// <param name="alias">Alternative name.</param>
    /// <param name="canonical">Canonical field.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("Y", "year")]
    [Arguments("YR", "year")]
    [Arguments("YRS", "year")]
    [Arguments("MON", "month")]
    [Arguments("MONS", "month")]
    [Arguments("D", "day")]
    [Arguments("DAYOFMONTH", "day")]
    [Arguments("H", "hour")]
    [Arguments("HR", "hour")]
    [Arguments("HRS", "hour")]
    [Arguments("M", "minute")]
    [Arguments("MIN", "minute")]
    [Arguments("MINS", "minute")]
    [Arguments("S", "second")]
    [Arguments("SEC", "second")]
    [Arguments("SECS", "second")]
    [Arguments("MSEC", "millisecond")]
    [Arguments("MSECS", "millisecond")]
    [Arguments("MSECOND", "millisecond")]
    [Arguments("MSECONDS", "millisecond")]
    [Arguments("USEC", "microsecond")]
    [Arguments("USECS", "microsecond")]
    [Arguments("USECOND", "microsecond")]
    [Arguments("USECONDS", "microsecond")]
    public async Task Equivalent(string alias, string canonical)
    {
        foreach (var source in new[] { "DATE '2024-08-19'", "TIMESTAMP '2024-08-19 14:35:47.123456'", "TIME '14:35:47.123456'" })
        {
            if (source.StartsWith("TIME ", StringComparison.Ordinal) && canonical is "year" or "month" or "day")
            {
                continue;
            }

            var sql = $"SELECT date_part('{alias}',{source}) AS a, date_part('{canonical}',{source}) AS b, "
                + $"extract({alias} FROM {source}) AS e, date_trunc('{alias}',{source}) AS t, date_trunc('{canonical}',{source}) AS u";
            var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
            await Assert.That(row["a"]).IsEqualTo(row["b"]);
            await Assert.That(row["e"]).IsEqualTo(row["b"]);
            await Assert.That(row["t"]).IsEqualTo(row["u"]);
        }
    }
}
