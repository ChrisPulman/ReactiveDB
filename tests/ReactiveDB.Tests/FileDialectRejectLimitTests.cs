// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks per-file CSV rejection allowances and rooted observer behavior.</summary>
public sealed class FileDialectRejectLimitTests
{
    /// <summary>CSV records with two bad values and two retained rows.</summary>
    private const string Input = "id\n1\nbad\n2\nwrong\n";

    /// <summary>Explicit recovery schema.</summary>
    private const string CsvOptions = "header=true, columns={'id':'INTEGER'}, ignore_errors=true";

    /// <summary>Expected retained rows across two files.</summary>
    private const int ExpectedRows = 4;

    /// <summary>Fixture file count.</summary>
    private const int FileCount = 2;

    /// <summary>Each file and each enumeration receives its own reporting allowance.</summary>
    /// <param name="limit">Per-file allowance, zero meaning unlimited.</param>
    /// <param name="perFile">Expected reports per file.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(1, 1)]
    [Arguments(0, 2)]
    public async Task GlobRejectLimitsArePerFileAndReplayable(int limit, int perFile)
    {
        using var root = new TransferRoot();
        _ = Directory.CreateDirectory(root.Combine("data"));
        await File.WriteAllTextAsync(root.Combine("data/a.csv"), Input);
        await File.WriteAllTextAsync(root.Combine("data/b.csv"), Input);
        var reports = new List<(string Path, CsvReject Reject)>();
        var options = new FileQueryOptions(0) { CsvRejected = (path, reject) => reports.Add((path, reject)) };
        var sql = $"SELECT id FROM read_csv('data/*.csv', {CsvOptions}, rejects_limit={limit}) ORDER BY id";
        var query = root.Database.QueryFilesSqlAsync(sql, options, CancellationToken.None);
        for (var pass = 0; pass < FileCount; pass++)
        {
            reports.Clear();
            var rows = await query.ToArrayAsync();
            await Assert.That(rows.Length).IsEqualTo(ExpectedRows);
            await Assert.That(reports.Count).IsEqualTo(FileCount * perFile);
            var firstCount = 0;
            var secondCount = 0;
            foreach (var report in reports)
            {
                if (report.Path == "data/a.csv")
                {
                    firstCount++;
                }

                if (report.Path == "data/b.csv")
                {
                    secondCount++;
                }

                await Assert.That(Path.IsPathRooted(report.Path)).IsFalse();
                await Assert.That(report.Reject.FieldNumber).IsEqualTo(1);
            }

            await Assert.That(firstCount).IsEqualTo(perFile);
            await Assert.That(secondCount).IsEqualTo(perFile);
        }
    }

    /// <summary>Observer exceptions propagate without becoming recoverable CSV parse errors.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CallbackFailuresPropagate()
    {
        using var root = new TransferRoot();
        await File.WriteAllTextAsync(root.Combine("a.csv"), Input);
        var failure = new InvalidOperationException("observer failure");
        var options = new FileQueryOptions(0) { CsvRejected = (_, _) => throw failure };
        const string sql = $"SELECT id FROM read_csv('a.csv', {CsvOptions}, rejects_limit=1)";
        var error = await Assert.That(async () => await root.Database.QueryFilesSqlAsync(sql, options, CancellationToken.None).ToArrayAsync()).Throws<InvalidOperationException>();
        await Assert.That(ReferenceEquals(error, failure)).IsTrue();
    }
}
