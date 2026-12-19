// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Evaluates SQL temporal functions over exact nanosecond timestamps supplied by a row source.</summary>
public sealed class NanosecondTimestampQueryTests
{
    /// <summary>Exact nanoseconds after the Unix epoch used for the sample row.</summary>
    private const long Sample = 1_700_000_000_123_456_789;

    /// <summary>Maps the sample to unzoned and UTC-adjusted columns.</summary>
    private static readonly Dictionary<string, Func<NanosecondTimestamp, object?>> Columns = new()
    {
        ["naive"] = static row => row with { IsAdjustedToUtc = false },
        ["utc"] = static row => row with { IsAdjustedToUtc = true },
    };

    /// <summary>Formats, shifts, truncates and extracts fields without losing nanoseconds.</summary>
    /// <param name="expression">Scalar expression over the sample columns.</param>
    /// <param name="expected">Invariant result text for the positive and negative samples.</param>
    /// <param name="negative">Invariant result text for the sample before the epoch.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("naive::VARCHAR", "2023-11-14 22:13:20.123456789", "1916-02-18 01:46:39.876543211")]
    [Arguments("(naive + INTERVAL '1 day')::VARCHAR", "2023-11-15 22:13:20.123456789", "1916-02-19 01:46:39.876543211")]
    [Arguments("(utc - INTERVAL '1 month')::VARCHAR", "2023-10-14 22:13:20.123456789", "1916-01-18 01:46:39.876543211")]
    [Arguments("naive::TIME::VARCHAR", "22:13:20.123456", "01:46:39.876543")]
    [Arguments("date_trunc('month', naive)::VARCHAR", "2023-11-01 00:00:00", "1916-02-01 00:00:00")]
    [Arguments("date_trunc('decade', naive)::VARCHAR", "2020-01-01 00:00:00", "1910-01-01 00:00:00")]
    [Arguments("date_part('decade', naive)::VARCHAR", "202", "191")]
    [Arguments("week(naive)::VARCHAR", "46", "7")]
    [Arguments("isoyear(utc)::VARCHAR", "2023", "1916")]
    [Arguments("date_trunc('week', naive)::VARCHAR", "2023-11-13 00:00:00", "1916-02-14 00:00:00")]
    [Arguments("typeof(unpivot_list(naive, naive))", "TIMESTAMP_NS[]", "TIMESTAMP_NS[]")]
    [Arguments("unpivot_list(naive, '2024-01-01'::TIMESTAMP_NS)[2]::VARCHAR", "2024-01-01 00:00:00", "2024-01-01 00:00:00")]
    [Arguments("(naive = naive)::VARCHAR", "true", "true")]
    public async Task Evaluates(string expression, string expected, string negative)
    {
        var rows = await Query($"SELECT {expression} AS v FROM inputs ORDER BY naive DESC").ToArrayAsync();
        const int count = 2;
        await Assert.That(rows.Length).IsEqualTo(count);
        await Assert.That(rows[0]["v"]).IsEqualTo(expected);
        await Assert.That(rows[1]["v"]).IsEqualTo(negative);
    }

    /// <summary>Distinguishes distinct exact timestamps when grouping.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CountsDistinctValues()
    {
        var row = await Query("SELECT count(DISTINCT naive) AS n, count(DISTINCT utc) AS z FROM inputs").SingleAsync();
        const long pair = 2;
        await Assert.That(row["n"]).IsEqualTo(pair);
        await Assert.That(row["z"]).IsEqualTo(pair);
    }

    /// <summary>Rejects comparisons across time lines and lists that mix timestamp precisions.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsIncompatibleTimelines()
    {
        await Assert.That(static async () => await Query("SELECT naive < utc AS v FROM inputs").ToArrayAsync()).Throws<InvalidOperationException>();
        await Assert.That(static async () => await Query("SELECT unpivot_list(naive, '2024-01-01'::TIMESTAMP_S) AS v FROM inputs").ToArrayAsync())
            .Throws<FormatException>();
    }

    /// <summary>Runs a query over one timestamp after the epoch and one before it.</summary>
    /// <param name="sql">Query over the inputs table.</param>
    /// <returns>Result rows.</returns>
    private static IAsyncEnumerable<IReadOnlyDictionary<string, object?>> Query(string sql)
    {
        NanosecondTimestamp[] inputs = [new(Sample, false), new(-Sample, true)];
        return inputs.ToAsyncEnumerable().QuerySql(sql, Columns);
    }
}
