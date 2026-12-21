// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks timezone promotion of extended timestamps in format lists.</summary>
public sealed class ParseDateExtendedListZoneTests
{
    /// <summary>Timestamp with timezone declaration.</summary>
    private const string AwareType = "TIMESTAMP WITH TIME ZONE";

    /// <summary>Result column name.</summary>
    private const string ValueColumn = "v";

    /// <summary>Promotes unzoned extended results when any candidate contains a zone directive.</summary>
    /// <param name="input">Astronomical year and date.</param>
    /// <param name="microseconds">Expected exact UTC epoch microseconds.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("0000-01-01", -62_167_219_200_000_000L)]
    [Arguments("-0001-01-01", -62_198_755_200_000_000L)]
    [Arguments("12000-01-01", 316_516_204_800_000_000L)]
    public async Task UnzonedExtendedMatch(string input, long microseconds)
    {
        string[] formats =
        [
            "['%Y-%m-%d','%Y-%m-%d %z']",
            "['%Y-%m-%d %z','%Y-%m-%d']",
            "['%Y-%m-%d','%Y-%m-%d %Z']",
            "['%Y-%m-%d %Z','%Y-%m-%d']"
        ];
        foreach (var format in formats)
        {
            var sql = $"SELECT strptime('{input}',{format}) AS v, try_strptime('{input}',{format}) AS tolerant, epoch_us(strptime('{input}',{format})) AS micros";
            var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
            var expected = new SqlExtendedTemporal(microseconds, SqlTemporalUnit.Instant);
            await Assert.That(row[ValueColumn]).IsEqualTo(expected);
            await Assert.That(row["tolerant"]).IsEqualTo(expected);
            await Assert.That(row["micros"]).IsEqualTo(microseconds);
        }
    }

    /// <summary>A zoned first match retains its offset-adjusted instant when an unzoned candidate follows.</summary>
    /// <param name="input">Text with a zone.</param>
    /// <param name="format">Zoned format followed by an unzoned candidate.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("1970-01-01 01:00 +01", "['%Y-%m-%d %H:%M %z','%Y-%m-%d']")]
    [Arguments("1970-01-01 00:00 UTC", "['%Y-%m-%d %H:%M %Z','%Y-%m-%d']")]
    public async Task ZonedFirstMatch(string input, string format)
    {
        var row = await new Database().Current.QuerySql(
            $"SELECT strptime('{input}',{format}) AS v, epoch_us(strptime('{input}',{format})) AS micros",
            CancellationToken.None).SingleAsync();
        await Assert.That(row[ValueColumn]).IsEqualTo(DateTimeOffset.UnixEpoch);
        await Assert.That(row["micros"]).IsEqualTo(0L);
    }

    /// <summary>Null and unsuccessful values remain null while empty results declare the aware type.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task NullsAndDeclaration()
    {
        const string formats = "['%Y-%m-%d','%Y-%m-%d %z']";
        var db = new Database();
        var row = await db.Current.QuerySql(
            $"SELECT strptime(NULL,{formats}) AS v, try_strptime('invalid',{formats}) AS invalid, try_strptime('12000-01-01',NULL) AS no_format",
            CancellationToken.None).SingleAsync();
        await Assert.That(row[ValueColumn]).IsNull();
        await Assert.That(row["invalid"]).IsNull();
        await Assert.That(row["no_format"]).IsNull();
        foreach (var candidate in new[] { formats, "['%Y-%m-%d %Z','%Y-%m-%d']" })
        {
            var metadata = await db.Current.QuerySql($"DESCRIBE SELECT try_strptime(NULL,{candidate}) AS v WHERE FALSE", CancellationToken.None).SingleAsync();
            await Assert.That(metadata["column_type"]).IsEqualTo(AwareType);
        }
    }
}
