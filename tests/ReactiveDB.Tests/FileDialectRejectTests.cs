// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks per-file CSV rejection diagnostics and recovery.</summary>
public sealed class FileDialectRejectTests
{
    /// <summary>Accepted identifiers across the two files.</summary>
    private static readonly int[] ExpectedIds = [1, 5, 6, 7];

    /// <summary>Ordered diagnostics with logical record and one-based field positions.</summary>
    private static readonly (string Path, CsvReject Reject)[] ExpectedRejects =
    [
        ("a.csv", new(4, 1, CsvRejectReason.Conversion)),
        ("a.csv", new(5, 1, CsvRejectReason.Conversion)),
        ("a.csv", new(6, 2, CsvRejectReason.Conversion)),
        ("a.csv", new(7, 2, CsvRejectReason.TooFewFields)),
        ("a.csv", new(8, 3, CsvRejectReason.TooManyFields)),
        ("b.csv", new(4, 1, CsvRejectReason.Conversion))
    ];

    /// <summary>Reports each invalid record once, in file and logical record order, while returning valid rows.</summary>
    /// <param name="function">CSV table function alias.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("read_csv")]
    [Arguments("read_csv_auto")]
    public async Task ReportsConversionAndWidthFailures(string function)
    {
        using var root = new TransferRoot();
        await File.WriteAllTextAsync(
            root.Combine("a.csv"),
            "ignored\nid,flag\n1,true\nbad,true\n2147483648,false\n2,wrong\n3\n4,true,extra\n5,true\n");
        await File.WriteAllTextAsync(root.Combine("b.csv"), "ignored\nid,flag\n6,false\n\"bad\nid\",true\n7,false\n");
        var reports = new List<(string Path, CsvReject Reject)>();
        const int byteLimit = 1024;
        var options = new FileQueryOptions(byteLimit) { CsvRejected = (path, reject) => reports.Add((path, reject)) };
        var sql = $"SELECT id, flag FROM {function}(['a.csv','b.csv'], skip=1, header=true, columns={{'id':'INTEGER','flag':'BOOLEAN'}}, ignore_errors=true) ORDER BY id";
        var rows = await root.Database.QueryFilesSqlAsync(sql, options, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(ExpectedIds.Length);
        for (var index = 0; index < rows.Length; index++)
        {
            await Assert.That(rows[index]["id"]).IsEqualTo(ExpectedIds[index]);
        }

        await Assert.That(reports.Count).IsEqualTo(ExpectedRejects.Length);
        for (var index = 0; index < ExpectedRejects.Length; index++)
        {
            await Assert.That(reports[index].Path).IsEqualTo(ExpectedRejects[index].Path);
            await Assert.That(reports[index].Reject).IsEqualTo(ExpectedRejects[index].Reject);
        }
    }

    /// <summary>Only invalid field conversions can be treated as rejected records.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RecoveryDoesNotHideControlFlowOrIoFailures()
    {
        await Assert.That(SqlFileCsv.RecoverableConversion(new FormatException())).IsTrue();
        await Assert.That(SqlFileCsv.RecoverableConversion(new OverflowException())).IsTrue();
        await Assert.That(SqlFileCsv.RecoverableConversion(new InvalidCastException())).IsTrue();
        await Assert.That(SqlFileCsv.RecoverableConversion(new ArgumentException())).IsTrue();
        await Assert.That(SqlFileCsv.RecoverableConversion(new OperationCanceledException())).IsFalse();
        await Assert.That(SqlFileCsv.RecoverableConversion(new IOException())).IsFalse();
    }
}
