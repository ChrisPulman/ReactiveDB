// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies CSV inference contracts for values outside the sample, dates and unsupported options.</summary>
public sealed class CsvInterchangeTests
{
    /// <summary>Automatic CSV query.</summary>
    private const string Query = "SELECT * FROM read_csv_auto('input')";

    /// <summary>Characters that push later records beyond the inference sample.</summary>
    private const int Padding = 70_000;

    /// <summary>Identifier of the record after the sample.</summary>
    private const long LateId = 3;

    /// <summary>Amount of the record after the sample.</summary>
    private const double LateAmount = 7;

    /// <summary>Values after the sample that violate the published schema fail with the column but without the value.</summary>
    /// <param name="late">The late record.</param>
    /// <param name="column">The rejected column.</param>
    /// <param name="type">The published type name.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("99999999999999999999,2.5,true", "id", "Int64")]
    [Arguments("3,oops,true", "amount", "Double")]
    [Arguments("3,2.5,maybe", "flag", "Boolean")]
    public async Task RejectsValuesOutsideSample(string late, string column, string type)
    {
        using var reader = new StringReader($"id,amount,flag,pad\n1,1.5,false,a\n2,2.5,true,\"{new string('x', Padding)}\"\n{late},b\n");
        var error = await Assert.ThrowsAsync<FormatException>(async () => await reader.QueryCsvAutoAsync(Query, CancellationToken.None).ToArrayAsync());
        await Assert.That(error!.Message).IsEqualTo($"CSV value in column '{column}' does not match the inferred {type} schema.");
    }

    /// <summary>Values after the sample that fit the published schema are converted without widening.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task KeepsPublishedSchemaAfterSample()
    {
        using var reader = new StringReader($"id,amount,flag,pad\n1,1.5,false,a\n2,2.5,true,\"{new string('x', Padding)}\"\n3,7,true,b\n");
        var rows = await reader.QueryCsvAutoAsync(Query, CancellationToken.None).ToArrayAsync();
        const int expected = 3;
        await Assert.That(rows.Length).IsEqualTo(expected);
        await Assert.That(rows[expected - 1]["id"]).IsEqualTo(LateId);
        await Assert.That(rows[expected - 1]["amount"]).IsEqualTo(LateAmount);
    }

    /// <summary>Only ISO dates are inferred, so ambiguous day and month orders remain text.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task AmbiguousDatesRemainText()
    {
        using var reader = new StringReader("iso,ambiguous\n2024-02-01,01/02/2024\n2024-03-04,03/04/2024\n");
        var rows = await reader.QueryCsvAutoAsync(Query, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows[0]["iso"]).IsEqualTo(DateTime.ParseExact("2024-02-01", "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture));
        await Assert.That(rows[0]["ambiguous"]).IsEqualTo("01/02/2024");
    }

    /// <summary>Reader options are rejected rather than silently ignored.</summary>
    /// <param name="sql">The query with options.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("SELECT * FROM read_csv('input', delim=';;')")]
    [Arguments("SELECT * FROM read_csv('input', sep=';', delim=',')")]
    [Arguments("SELECT * FROM read_csv('input', nullstr=NA)")]
    [Arguments("SELECT * FROM read_csv('input', header=maybe, columns={'id':'INTEGER'})")]
    public async Task RejectsReaderOptions(string sql)
    {
        using var reader = new StringReader("id\n1\n");
        await Assert.That(async () => await reader.QueryCsvAutoAsync(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
    }
}
