// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks diagnostics for records with an incorrect declared CSV width.</summary>
public sealed class CsvWidthRejectTests
{
    /// <summary>Columns for the CSV recovery fixture.</summary>
    private const string Columns = "columns={'a':'VARCHAR','b':'VARCHAR','c':'VARCHAR'}";

    /// <summary>Reports the first missing and extra fields using logical record numbers across multiline records.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task WidthErrorsWithHeaderAndMultilineRecords()
    {
        const int expectedRows = 2;
        const int expectedRejects = 2;
        const int shortRecord = 3;
        const int wideRecord = 4;
        const int missingField = 3;
        const int extraField = 4;
        using var reader = new StringReader("a,b,c\n\"valid\nline\",b,c\n\"short\nline\",b\n\"wide\nline\",b,c,extra,another\nlast,b,c\n");
        var rejects = new List<CsvReject>();
        const string sql = $"SELECT * FROM read_csv_auto('input', header=true, sep=',', {Columns}, ignore_errors=true)";

        var rows = await reader.QueryCsvWithRejectsAsync(sql, rejects.Add, CancellationToken.None).ToArrayAsync();

        await Assert.That(rows.Length).IsEqualTo(expectedRows);
        await Assert.That(rows[0]["a"]).IsEqualTo("valid\nline");
        await Assert.That(rows[1]["a"]).IsEqualTo("last");
        await Assert.That(rejects.Count).IsEqualTo(expectedRejects);
        await Assert.That(rejects[0].RecordNumber).IsEqualTo((long)shortRecord);
        await Assert.That(rejects[0].FieldNumber).IsEqualTo(missingField);
        await Assert.That(rejects[0].Reason).IsEqualTo(CsvRejectReason.TooFewFields);
        await Assert.That(rejects[1].RecordNumber).IsEqualTo((long)wideRecord);
        await Assert.That(rejects[1].FieldNumber).IsEqualTo(extraField);
        await Assert.That(rejects[1].Reason).IsEqualTo(CsvRejectReason.TooManyFields);
    }

    /// <summary>Numbers the first headerless record from one and reports the earliest missing field.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task WidthErrorWithoutHeaderStartsAtOne()
    {
        using var reader = new StringReader("only\nfirst,second,third\n");
        var rejects = new List<CsvReject>();
        const string sql = $"SELECT * FROM read_csv('input', header=false, sep=',', {Columns}, ignore_errors=true)";

        var rows = await reader.QueryCsvWithRejectsAsync(sql, rejects.Add, CancellationToken.None).ToArrayAsync();

        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0]["a"]).IsEqualTo("first");
        await Assert.That(rejects.Count).IsEqualTo(1);
        await Assert.That(rejects[0].RecordNumber).IsEqualTo(1L);
        const int firstMissing = 2;
        await Assert.That(rejects[0].FieldNumber).IsEqualTo(firstMissing);
        await Assert.That(rejects[0].Reason).IsEqualTo(CsvRejectReason.TooFewFields);
    }
}
