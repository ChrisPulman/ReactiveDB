// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks validation when every series argument is inferred from an outer row.</summary>
public sealed class SqlInferredSeriesErrorTests
{
    /// <summary>Rejects incompatible inferred endpoint and step types during enumeration.</summary>
    /// <param name="arguments">The three outer row values.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("1, DATE '2024-01-02', INTERVAL 1 DAY")]
    [Arguments("DATE '2024-01-01', 2, INTERVAL 1 DAY")]
    [Arguments("DATE '2024-01-01', DATE '2024-01-02', 1")]
    [Arguments("1, 2, INTERVAL 1 DAY")]
    [Arguments("1, 2, DATE '2024-01-01'")]
    [Arguments("DATE '2024-01-01', DATE '2024-01-02', INTERVAL 0 DAY")]
    [Arguments("DATE '2024-01-01', DATE '2024-01-02', INTERVAL '1 month -1 day'")]
    [Arguments("DATE '2024-01-01', DATE '2024-01-02', INTERVAL '-1 month 1 day'")]
    [Arguments("TIMESTAMPTZ '2024-01-01 00:00:00+00', TIMESTAMP '2024-01-02 00:00:00', INTERVAL 1 DAY")]
    [Arguments("TIMESTAMP '2024-01-01 00:00:00', TIMESTAMPTZ '2024-01-02 00:00:00+00', INTERVAL 1 DAY")]
    [Arguments("1, 2, 0")]
    public async Task InvalidInferredArguments(string arguments)
    {
        var sql = $"SELECT s.i FROM (VALUES ({arguments})) t(a,b,s), generate_series(t.a,t.b,t.s) s(i)";
        await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
    }
}
