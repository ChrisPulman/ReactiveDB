// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks constant date-part lists and structured projection.</summary>
public sealed class DatePartStructTests
{
    /// <summary>Preserves requested names, order and derived field selection.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Projection()
    {
        const int year = 2024;
        await GroupingAssertions.CheckAsync("SELECT unnest(date_part(['year'], DATE '2024-01-01'))", [[year]]);
        await GroupingAssertions.CheckAsync("SELECT unnest(datepart(['year'], DATE '2024-01-01'))", [[year]]);
        const int month = 3;
        await GroupingAssertions.CheckAsync("SELECT p.* FROM (SELECT date_part(['epoch'], INTERVAL '1 second') AS p) t", [[1D]]);
        await GroupingAssertions.CheckAsync("SELECT p.* FROM (SELECT date_part(['year','month'], DATE '2024-03-02') AS p) t", [[year, month]]);
        await GroupingAssertions.CheckAsync("SELECT struct_extract(datepart(['year','month'], DATE '2024-03-02'), 'year')", [[year]]);
        await GroupingAssertions.CheckAsync("SELECT p.* FROM (SELECT date_part(['year','month'], NULL) AS p) t", [[null, null]]);
    }

    /// <summary>Rejects invalid schemas before consuming data.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Invalid()
    {
        const int tooMany = 257;
        var fields = new string[tooMany];
        for (var index = 0; index < fields.Length; index++)
        {
            fields[index] = $"'field{index}'";
        }

        var oversized = $"SELECT date_part([{string.Join(',', fields)}], DATE '2024-01-01')";
        await Assert.That(async () => await new Database().Current.QuerySql(oversized, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
        foreach (var sql in new[]
        {
            "SELECT date_part([],DATE '2024-01-01')",
            "SELECT date_part(['year','YEAR'],DATE '2024-01-01')",
            "SELECT date_part(['unknown'],DATE '2024-01-01')",
            "SELECT date_part([1],DATE '2024-01-01')",
            "SELECT date_part(['year'] DATE '2024-01-01')",
        })
        {
            await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
        }
    }
}
