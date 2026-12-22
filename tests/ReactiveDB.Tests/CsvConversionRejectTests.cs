// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks reported CSV conversion failures and recovery.</summary>
public sealed class CsvConversionRejectTests
{
    /// <summary>Reports the first failed field of each rejected record and continues reading.</summary>
    /// <param name="function">Reader function alias.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("read_csv")]
    [Arguments("read_csv_auto")]
    public async Task ReportsConversionFailures(string function)
    {
        using var reader = new StringReader("id,enabled\n1,true\ninvalid,true\n2147483648,false\n2,perhaps\nbad,also-bad\n3,false\n");
        var sql = $"SELECT * FROM {function}('input', header=true, columns={{'id':'INTEGER','enabled':'BOOLEAN'}}, ignore_errors=true)";
        var rejects = new List<CsvReject>();
        var rows = await reader.QueryCsvWithRejectsAsync(sql, rejects.Add, CancellationToken.None).ToArrayAsync();

        const int expectedRows = 2;
        const int lastId = 3;
        await Assert.That(rows.Length).IsEqualTo(expectedRows);
        await Assert.That(rows[0]["id"]).IsEqualTo(1);
        await Assert.That((bool)rows[0]["enabled"]!).IsTrue();
        await Assert.That(rows[1]["id"]).IsEqualTo(lastId);
        await Assert.That((bool)rows[1]["enabled"]!).IsFalse();

        const int invalidId = 3;
        const int overflow = 4;
        const int invalidFlag = 5;
        const int bothInvalid = 6;
        const int flagField = 2;
        (long Record, int Field)[] expected = [(invalidId, 1), (overflow, 1), (invalidFlag, flagField), (bothInvalid, 1)];
        await Assert.That(rejects.Count).IsEqualTo(expected.Length);
        for (var i = 0; i < expected.Length; i++)
        {
            await Assert.That(rejects[i].RecordNumber).IsEqualTo(expected[i].Record);
            await Assert.That(rejects[i].FieldNumber).IsEqualTo(expected[i].Field);
            await Assert.That(rejects[i].Reason).IsEqualTo(CsvRejectReason.Conversion);
        }
    }
}
