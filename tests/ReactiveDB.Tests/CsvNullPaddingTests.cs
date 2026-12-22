// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks null padding for declared CSV columns through SQL queries.</summary>
public sealed class CsvNullPaddingTests
{
    /// <summary>Accepted row count.</summary>
    private const int ExpectedRows = 4;

    /// <summary>Last accepted identifier.</summary>
    private const int LastId = 4;

    /// <summary>Source for the CSV recovery fixture.</summary>
    private const string Source = "read_csv_auto('input', header=true, columns={'id':'INTEGER','name':'VARCHAR','amount':'INTEGER'}, nullstr='NA', null_padding=true)";

    /// <summary>Input for the CSV recovery fixture.</summary>
    private const string Input = "id,name,amount\n1,alpha,10\n2,,20\n3,NA,30\n4\n";

    /// <summary>Missing trailing cells become null independently of empty cells and the configured marker.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task ProjectsPaddedAndExplicitValues()
    {
        using var reader = new StringReader(Input);
        var rows = await reader.QueryCsvAutoAsync($"SELECT id, name, amount FROM {Source} ORDER BY id", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(ExpectedRows);
        await Assert.That(rows[0]["name"]).IsEqualTo("alpha");
        await Assert.That(rows[1]["name"]).IsEqualTo(string.Empty);
        await Assert.That(rows[2]["name"]).IsNull();
        await Assert.That(rows[3]["id"]).IsEqualTo(LastId);
        await Assert.That(rows[3]["name"]).IsNull();
        await Assert.That(rows[3]["amount"]).IsNull();
    }

    /// <summary>Aggregates include padded rows but ignore their null values.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task AggregatesPaddedRows()
    {
        using var reader = new StringReader(Input);
        const long names = 2;
        const long amounts = 3;
        const long total = 60;
        var row = await reader.QueryCsvAutoAsync($"SELECT COUNT(*) AS rows, COUNT(name) AS names, COUNT(amount) AS amounts, SUM(amount) AS total FROM {Source}", CancellationToken.None).SingleAsync();
        await Assert.That(Convert.ToInt64(row["rows"])).IsEqualTo((long)ExpectedRows);
        await Assert.That(Convert.ToInt64(row["names"])).IsEqualTo(names);
        await Assert.That(Convert.ToInt64(row["amounts"])).IsEqualTo(amounts);
        await Assert.That(Convert.ToInt64(row["total"])).IsEqualTo(total);
    }

    /// <summary>Padding does not accept extra cells, and absent cells remain strict when disabled.</summary>
    /// <param name="option">Padding option.</param>
    /// <param name="record">Malformed record.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("null_padding=true", "1,alpha,10,extra")]
    [Arguments("null_padding=false", "1,alpha")]
    public async Task RejectsInvalidWidth(string option, string record)
    {
        using var reader = new StringReader($"id,name,amount\n{record}\n");
        var sql = $"SELECT * FROM read_csv_auto('input', header=true, columns={{'id':'INTEGER','name':'VARCHAR','amount':'INTEGER'}}, {option})";
        await Assert.That(async () => await reader.QueryCsvAutoAsync(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
    }
}
