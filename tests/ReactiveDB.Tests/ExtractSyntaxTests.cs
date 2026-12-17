// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks calendar extraction syntax.</summary>
public sealed class ExtractSyntaxTests
{
    /// <summary>Reads unquoted and quoted fields and nested source expressions.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Fields()
    {
        const int year = 2024;
        const int quarter = 3;
        const string sql = "SELECT extract(year FROM DATE '2024-08-19'), EXTRACT('quarter' FROM date_trunc('month',DATE '2024-08-19')), extract(day FROM NULL)";
        await GroupingAssertions.CheckAsync(sql, [[year, quarter, null]]);
    }

    /// <summary>Rejects missing fields, delimiters and incompatible sources.</summary>
    /// <param name="sql">Invalid query.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("SELECT extract(")]
    [Arguments("SELECT extract(year,DATE '2024-01-01')")]
    [Arguments("SELECT extract(year FROM 1)")]
    [Arguments("SELECT extract(unknown FROM DATE '2024-01-01')")]
    public async Task Invalid(string sql) =>
        await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
}
