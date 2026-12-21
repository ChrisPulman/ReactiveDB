// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Reject reporting after bounded CSV schema inference.</summary>
public sealed class CsvInferenceRejectTests
{
    /// <summary>Skips a late conversion failure once and continues with the valid tail.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task ReportsLateConversionAndContinues()
    {
        const int padding = 70_000;
        using var reader = new StringReader($"id,name\n1,alpha\n2,{new string('x', padding)}\ninvalid,rejected\n3,tail\n");
        var rejects = new List<CsvReject>();
        var rows = await reader.QueryCsvWithRejectsAsync(
            "SELECT * FROM read_csv_auto('input', ignore_errors=true)",
            rejects.Add,
            CancellationToken.None).ToArrayAsync();

        const int expectedRows = 3;
        const long rejectedRecord = 4;
        const long tailId = 3;
        await Assert.That(rows.Length).IsEqualTo(expectedRows);
        await Assert.That(rows[0]["id"]).IsEqualTo(1L);
        await Assert.That(rows[1]["name"]).IsEqualTo(new string('x', padding));
        await Assert.That(rows[2]["id"]).IsEqualTo(tailId);
        await Assert.That(rows[2]["name"]).IsEqualTo("tail");
        await Assert.That(rejects.Count).IsEqualTo(1);
        await Assert.That(rejects[0].RecordNumber).IsEqualTo(rejectedRecord);
        await Assert.That(rejects[0].FieldNumber).IsEqualTo(1);
        await Assert.That(rejects[0].Reason).IsEqualTo(CsvRejectReason.Conversion);
    }
}
