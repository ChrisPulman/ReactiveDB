// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks the calendar era.</summary>
public sealed class EraTests
{
    /// <summary>The era is one from year 1 and zero before it.</summary>
    /// <param name="expression">SQL expressions.</param>
    /// <param name="expected">Result cells.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("era(DATE '2024-01-01') AS a, era(DATE '0001-01-01') AS b, era(make_date(0, 12, 31)) AS c, era(DATE '-0043-03-15') AS d", "1,1,0,0")]
    [Arguments("extract(era FROM TIMESTAMP '2024-01-01 00:00:00') AS a, date_part('era', DATE '2024-01-01') AS b, date_part(lower('ERA'), DATE '2024-01-01') AS c", "1,1,1")]
    [Arguments("era(NULL::DATE) AS a, era('infinity'::DATE) AS b, typeof(era(DATE '2024-01-01')) AS c", "NULL,NULL,INTEGER")]
    [Arguments("to_json(date_part(['era', 'year'], DATE '2024-01-01'))", "{\"era\":1,\"year\":2024}")]
    public async Task EraStartsWithYearOne(string expression, string expected) =>
        await Assert.That(await QueryAnswers.ReadAsync($"SELECT {expression}")).IsEqualTo(expected);

    /// <summary>Times, intervals and truncation have no era.</summary>
    /// <param name="expression">SQL expressions.</param>
    /// <param name="expected">Part of the error.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("era(TIME '01:00:00')", "time field")]
    [Arguments("era(INTERVAL 1 YEAR)", "Intervals have no era.")]
    [Arguments("date_trunc('era', INTERVAL 1 YEAR)", "Intervals have no era.")]
    [Arguments("date_part('era', INTERVAL 1 YEAR)", "Intervals have no era.")]
    [Arguments("date_trunc('era', DATE '2024-01-01')", "Unsupported date unit")]
    public async Task EraNeedsADate(string expression, string expected)
    {
        var error = await Assert.That(async () => await QueryAnswers.ReadAsync($"SELECT {expression}")).Throws<FormatException>();
        await Assert.That(error!.Message).Contains(expected);
    }
}
