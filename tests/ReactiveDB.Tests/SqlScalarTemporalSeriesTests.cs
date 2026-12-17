// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks scalar temporal lists against table progressions.</summary>
public sealed class SqlScalarTemporalSeriesTests
{
    /// <summary>Checks promoted timestamp lists and endpoint semantics.</summary>
    /// <param name="name">Function.</param>
    /// <param name="arguments">Bounds.</param>
    /// <returns>Test task.</returns>
    [Test]
    [Arguments("range", "DATE '2024-01-01', DATE '2024-01-03', INTERVAL 1 DAY")]
    [Arguments("generate_series", "DATE '2024-01-03', DATE '2024-01-01', INTERVAL '-1 day'")]
    [Arguments("range", "DATE '2024-01-03', DATE '2024-01-01', INTERVAL 1 DAY")]
    [Arguments("generate_series", "DATE '9999-12-30', DATE '9999-12-31', INTERVAL 2 DAY")]
    [Arguments("generate_series", "DATE '2024-01-01', DATE '2024-01-03', INTERVAL 1 DAY")]
    [Arguments("generate_series", "DATE '2024-01-31', DATE '2024-03-31', INTERVAL 1 MONTH")]
    [Arguments("generate_series", "DATE '2024-03-31', DATE '2024-01-01', INTERVAL '-1 month'")]
    [Arguments("generate_series", "TIMESTAMP '2024-01-01', TIMESTAMP '2024-01-01 00:00:01', INTERVAL 500 MILLISECOND")]
    [Arguments("generate_series", "TIMESTAMP '2024-01-01 00:00:01', TIMESTAMP '2024-01-01', INTERVAL '-500 milliseconds'")]
    public async Task MatchesTable(string name, string arguments)
    {
        var database = new Database().Current;
        var row = await database.QuerySql($"SELECT {name}({arguments}) AS xs", CancellationToken.None).SingleAsync();
        var list = (System.Collections.IList)row["xs"]!;
        var expected = await database.QuerySql($"SELECT * FROM {name}({arguments}) t(i)", CancellationToken.None).ToArrayAsync();
        await Assert.That(list.Count).IsEqualTo(expected.Length);
        for (var i = 0; i < list.Count; i++)
        {
            await Assert.That(list[i]).IsEqualTo(expected[i]["i"]);
        }
    }

    /// <summary>Rejects incompatible bounds and invalid intervals.</summary>
    /// <param name="arguments">Invalid arguments.</param>
    /// <returns>Test task.</returns>
    [Test]
    [Arguments("DATE '2024-01-01'")]
    [Arguments("DATE '2024-01-01', DATE '2024-01-02', 1")]
    [Arguments("DATE '2024-01-01', 2, INTERVAL 1 DAY")]
    [Arguments("DATE '2024-01-01', DATE '2024-01-02', INTERVAL 0 DAY")]
    [Arguments("DATE '2024-01-01', DATE '2024-01-02', INTERVAL '1 month -1 day'")]
    public async Task InvalidArguments(string arguments) =>
        await Assert.That(async () => await new Database().Current.QuerySql($"SELECT range({arguments}) AS xs", CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
}
