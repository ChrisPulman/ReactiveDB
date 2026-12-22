// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks CSV reject reporting limits independently of row recovery.</summary>
public sealed class CsvRejectLimitTests
{
    /// <summary>Input for the CSV recovery fixture.</summary>
    private const string Input = "id,name\n1,first\nbad,invalid\n2,second\nwrong,invalid\n3,last\n";

    /// <summary>Options for the CSV recovery fixture.</summary>
    private const string Options = "header=true, columns={'id':'INTEGER','name':'VARCHAR'}, ignore_errors=true";

    /// <summary>Caps reports without stopping recovery; zero reports all rejects.</summary>
    /// <param name="limit">Maximum reports, or zero for unlimited.</param>
    /// <param name="expectedReports">Expected number of reports.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments(1, 1)]
    [Arguments(0, 2)]
    public async Task LimitOnlyControlsReports(int limit, int expectedReports)
    {
        const int secondId = 2;
        const int lastId = 3;
        const int expectedRows = 3;
        const long firstReject = 3;
        const long secondReject = 5;
        using var reader = new StringReader(Input);
        var rejects = new List<CsvReject>();
        var sql = $"SELECT * FROM read_csv_auto('input', {Options}, rejects_limit={limit})";
        var rows = await reader.QueryCsvWithRejectsAsync(sql, rejects.Add, CancellationToken.None).ToArrayAsync();

        await Assert.That(rows.Length).IsEqualTo(expectedRows);
        await Assert.That(rows[0]["id"]).IsEqualTo(1);
        await Assert.That(rows[1]["id"]).IsEqualTo(secondId);
        await Assert.That(rows[2]["id"]).IsEqualTo(lastId);
        await Assert.That(rejects.Count).IsEqualTo(expectedReports);
        await Assert.That(rejects[0].RecordNumber).IsEqualTo(firstReject);
        if (limit == 0)
        {
            await Assert.That(rejects[1].RecordNumber).IsEqualTo(secondReject);
        }
    }

    /// <summary>Each query receives its own reporting allowance.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task LimitResetsForEachQuery()
    {
        const int expectedRows = 3;
        const int expectedReports = 2;
        const long firstReject = 3;
        var rejects = new List<CsvReject>();
        const string sql = $"SELECT * FROM read_csv_auto('input', {Options}, rejects_limit=1)";
        using var first = new StringReader(Input);
        using var second = new StringReader(Input);

        var firstRows = await first.QueryCsvWithRejectsAsync(sql, rejects.Add, CancellationToken.None).ToArrayAsync();
        var secondRows = await second.QueryCsvWithRejectsAsync(sql, rejects.Add, CancellationToken.None).ToArrayAsync();

        await Assert.That(firstRows.Length).IsEqualTo(expectedRows);
        await Assert.That(secondRows.Length).IsEqualTo(expectedRows);
        await Assert.That(rejects.Count).IsEqualTo(expectedReports);
        await Assert.That(rejects[0].RecordNumber).IsEqualTo(firstReject);
        await Assert.That(rejects[1].RecordNumber).IsEqualTo(firstReject);
    }
}
