// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks temporal series inferred entirely from correlated outer values.</summary>
public sealed class SqlInferredSeriesTests
{
    /// <summary>Checks calendar steps, endpoint rules, and ordinality for each outer row.</summary>
    /// <param name="function">The series function.</param>
    /// <param name="join">The implicit lateral join syntax.</param>
    /// <param name="expected">Expected dates for each outer row.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("generate_series", ",", "2024-01-31,2024-02-29,2024-03-29;2024-03-31,2024-02-29,2024-01-29")]
    [Arguments("generate_series", "CROSS JOIN", "2024-01-31,2024-02-29,2024-03-29;2024-03-31,2024-02-29,2024-01-29")]
    [Arguments("range", ",", "2024-01-31,2024-02-29;2024-03-31,2024-02-29")]
    [Arguments("range", "CROSS JOIN", "2024-01-31,2024-02-29;2024-03-31,2024-02-29")]
    public async Task OuterValuesDetermineTemporalSeries(string function, string join, string expected)
    {
        const string outerRows = "(VALUES (1, DATE '2024-01-31', DATE '2024-03-29', INTERVAL 1 MONTH), (2, DATE '2024-03-31', DATE '2024-01-29', INTERVAL '-1 month')) t(id,a,b,s)";
        var sql = $"SELECT t.id,g.i,g.p FROM {outerRows} {join} {function}(t.a,t.b,t.s) WITH ORDINALITY g(i,p) ORDER BY t.id,g.p";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        var groups = expected.Split(';');
        var rowIndex = 0;
        for (var groupIndex = 0; groupIndex < groups.Length; groupIndex++)
        {
            var dates = groups[groupIndex].Split(',');
            for (var dateIndex = 0; dateIndex < dates.Length; dateIndex++)
            {
                await Assert.That(rowIndex < rows.Length).IsTrue();
                await Assert.That(Convert.ToInt64(rows[rowIndex]["id"], System.Globalization.CultureInfo.InvariantCulture)).IsEqualTo((long)groupIndex + 1);
                await Assert.That(rows[rowIndex]["i"]).IsEqualTo(DateTime.Parse(dates[dateIndex], System.Globalization.CultureInfo.InvariantCulture));
                await Assert.That(rows[rowIndex]["p"]).IsEqualTo((long)dateIndex + 1);
                rowIndex++;
            }
        }

        await Assert.That(rows.Length).IsEqualTo(rowIndex);
    }
}
