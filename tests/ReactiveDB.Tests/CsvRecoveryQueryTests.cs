// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB.Tests;

/// <summary>Checks SQL operations over CSV rows retained after conversion errors.</summary>
public sealed class CsvRecoveryQueryTests
{
    /// <summary>Aggregate alias.</summary>
    private const string Total = "total";

    /// <summary>Filters and orders valid rows on both sides of a rejected record.</summary>
    /// <param name="function">CSV reader function.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("read_csv")]
    [Arguments("read_csv_auto")]
    public async Task FiltersAndOrdersRecoveredRows(string function)
    {
        using var reader = new StringReader("id,name\n3,third\nbad,rejected\n1,first\n2,second\n");
        var sql = $"SELECT id, name FROM {function}('input', header=true, columns={{'id':'INTEGER','name':'VARCHAR'}}, ignore_errors=true) WHERE id > 1 ORDER BY id";
        var rows = await reader.QueryCsvAutoAsync(sql, CancellationToken.None).ToArrayAsync();
        const int expectedRows = 2;
        const int secondId = 2;
        const int thirdId = 3;
        await Assert.That(rows.Length).IsEqualTo(expectedRows);
        await Assert.That(rows[0]["id"]).IsEqualTo(secondId);
        await Assert.That(rows[0]["name"]).IsEqualTo("second");
        await Assert.That(rows[1]["id"]).IsEqualTo(thirdId);
        await Assert.That(rows[1]["name"]).IsEqualTo("third");
    }

    /// <summary>Counts and sums only valid rows after conversion rejects a record.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task AggregatesRecoveredRows()
    {
        using var reader = new StringReader("id,amount\n1,10\n2,bad\n3,30\n4,20\n");
        const string sql = "SELECT COUNT(*) AS n, SUM(amount) AS total FROM read_csv_auto('input', header=true, columns={'id':'INTEGER','amount':'INTEGER'}, ignore_errors=true)";
        var rows = await reader.QueryCsvAutoAsync(sql, CancellationToken.None).ToArrayAsync();
        const long expectedCount = 3;
        const long expectedTotal = 60;
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(Convert.ToInt64(rows[0]["n"], CultureInfo.InvariantCulture)).IsEqualTo(expectedCount);
        await Assert.That(Convert.ToInt64(rows[0][Total], CultureInfo.InvariantCulture)).IsEqualTo(expectedTotal);
    }

    /// <summary>Groups only valid rows, including records following a rejected record.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task GroupsRecoveredRows()
    {
        using var reader = new StringReader("category,amount\na,10\nb,bad\nb,7\na,20\nb,3\n");
        const string sql = "SELECT category, COUNT(*) AS n, SUM(amount) AS total FROM read_csv_auto('input', header=true, columns={'category':'VARCHAR','amount':'INTEGER'}, ignore_errors=true) "
            + "GROUP BY category ORDER BY category";
        var rows = await reader.QueryCsvAutoAsync(sql, CancellationToken.None).ToArrayAsync();
        const int expectedRows = 2;
        const long expectedCount = 2;
        const long firstTotal = 30;
        const long secondTotal = 10;
        await Assert.That(rows.Length).IsEqualTo(expectedRows);
        await Assert.That(rows[0]["category"]).IsEqualTo("a");
        await Assert.That(Convert.ToInt64(rows[0]["n"], CultureInfo.InvariantCulture)).IsEqualTo(expectedCount);
        await Assert.That(Convert.ToInt64(rows[0][Total], CultureInfo.InvariantCulture)).IsEqualTo(firstTotal);
        await Assert.That(rows[1]["category"]).IsEqualTo("b");
        await Assert.That(Convert.ToInt64(rows[1]["n"], CultureInfo.InvariantCulture)).IsEqualTo(expectedCount);
        await Assert.That(Convert.ToInt64(rows[1][Total], CultureInfo.InvariantCulture)).IsEqualTo(secondTotal);
    }
}
