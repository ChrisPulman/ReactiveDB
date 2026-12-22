// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;

namespace ReactiveDB.Tests;

/// <summary>Checks recoverable CSV errors during inference and subsequent file execution.</summary>
public sealed class FileDialectInferenceRecoveryTests
{
    /// <summary>Relative CSV source name.</summary>
    private const string Input = "inferred.csv";

    /// <summary>Whole-file byte allowance unrelated to streaming CSV.</summary>
    private const int ByteLimit = 1024;

    /// <summary>Bounded CSV inference sample size.</summary>
    private const int SampleRows = 256;

    /// <summary>Reports malformed sample widths only during execution, not discovery.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task SampleWidthErrorsAreSkippedAndReportedOnce()
    {
        using var root = new TransferRoot();
        await File.WriteAllTextAsync(root.Combine(Input), "id,name\n1,one\n2\n3,three,extra\n4,four\n");
        var rejects = new List<(string Path, CsvReject Reject)>();
        var options = new FileQueryOptions(ByteLimit) { CsvRejected = (path, reject) => rejects.Add((path, reject)) };
        const string sql = "SELECT id FROM read_csv('inferred.csv', header=true, ignore_errors=true) ORDER BY id";
        var rows = await root.Database.QueryFilesSqlAsync(sql, options, CancellationToken.None).ToArrayAsync();
        const int expectedRows = 2;
        const long lastId = 4;
        await Assert.That(rows.Length).IsEqualTo(expectedRows);
        await Assert.That(rows[0]["id"]).IsEqualTo((object)1L);
        await Assert.That(rows[1]["id"]).IsEqualTo((object)lastId);
        await Assert.That(rejects.Count).IsEqualTo(expectedRows);
        await Assert.That(rejects[0].Path).IsEqualTo(Input);
        await Assert.That(rejects[0].Reject.Reason).IsEqualTo(CsvRejectReason.TooFewFields);
        await Assert.That(rejects[1].Path).IsEqualTo(Input);
        await Assert.That(rejects[1].Reject.Reason).IsEqualTo(CsvRejectReason.TooManyFields);
    }

    /// <summary>Missing fields become SQL null without being rejected when padding is enabled.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task NullPaddingRetainsShortSampleRows()
    {
        using var root = new TransferRoot();
        await File.WriteAllTextAsync(root.Combine(Input), "id,name\n1,one\n2\n");
        var rejects = new List<CsvReject>();
        var options = new FileQueryOptions(ByteLimit) { CsvRejected = (_, reject) => rejects.Add(reject) };
        const string sql = "SELECT name FROM read_csv('inferred.csv', header=true, ignore_errors=true, null_padding=true) WHERE id=2";
        var row = await root.Database.QueryFilesSqlAsync(sql, options, CancellationToken.None).SingleAsync();
        await Assert.That(row["name"]).IsNull();
        await Assert.That(rejects.Count).IsEqualTo(0);
    }

    /// <summary>A conversion failure beyond the inferred sample is reported once and skipped.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task TypedTailConversionIsRecoverable()
    {
        using var root = new TransferRoot();
        var content = new StringBuilder("id\n");
        for (var index = 0; index < SampleRows; index++)
        {
            _ = content.Append("1\n");
        }

        _ = content.Append("bad\n2\n");
        await File.WriteAllTextAsync(root.Combine(Input), content.ToString());
        var rejects = new List<CsvReject>();
        var options = new FileQueryOptions(ByteLimit) { CsvRejected = (_, reject) => rejects.Add(reject) };
        const string sql = "SELECT id FROM read_csv('inferred.csv', header=true, ignore_errors=true)";
        var rows = await root.Database.QueryFilesSqlAsync(sql, options, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(SampleRows + 1);
        await Assert.That(rejects.Count).IsEqualTo(1);
        await Assert.That(rejects[0].Reason).IsEqualTo(CsvRejectReason.Conversion);
    }

    /// <summary>Malformed CSV framing remains fatal with row error recovery enabled.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task MalformedQuotingRemainsFatal()
    {
        using var root = new TransferRoot();
        await File.WriteAllTextAsync(root.Combine(Input), "id,name\n1,\"unterminated\n");
        const string sql = "SELECT * FROM read_csv('inferred.csv', header=true, ignore_errors=true)";
        await Assert.That(async () => await root.Database.QueryFilesSqlAsync(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
    }
}
