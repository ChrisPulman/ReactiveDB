// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.Json;

namespace ReactiveDB.Tests;

/// <summary>Checks the masked contract without depending on exception message formatting.</summary>
public sealed class FileDiagnosticTests
{
    /// <summary>CSV file.</summary>
    private const string Input = "rows.csv";

    /// <summary>Accepted rows.</summary>
    private const int Accepted = 2;

    /// <summary>Rejected record.</summary>
    private const long Rejected = 3;

    /// <summary>Last physical line.</summary>
    private const long EndLine = 4;

    /// <summary>Second position.</summary>
    private const long Second = 2;

    /// <summary>Reading retained diagnostics requires a live snapshot.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RequiresSnapshot() =>
        await Assert.That(static () => ((DatabaseSnapshot)null!).GetFileDiagnostics()).Throws<ArgumentNullException>();

    /// <summary>Counts physical lines separately across CRLF inside a field.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReportsSkippedFields()
    {
        using var root = new TransferRoot();
        await File.WriteAllTextAsync(root.Combine(Input), "id,v\r\n1,\"a\r\nb\"\r\nsecret,x\r\n2,y");
        var reports = new List<FileDiagnostic>();
        var options = new FileQueryOptions(1) { Rejected = reports.Add };
        const string sql = "SELECT * FROM read_csv('rows.csv', header=true, columns={'id':'INTEGER','v':'VARCHAR'}, ignore_errors=true)";
        var rows = await root.Database.QueryFilesSqlAsync(sql, options, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(Accepted);
        await Assert.That(reports.Count).IsEqualTo(1);
        await Assert.That(reports[0]).IsEqualTo(new("CSV_CONVERSION", Input, Rejected, EndLine, "1"));
        await Assert.That(reports[0].Excerpt).IsEqualTo("[redacted]");
    }

    /// <summary>Keeps the original CSV exception and attaches the source position.</summary>
    /// <param name="input">Invalid record.</param>
    /// <param name="code">Expected classification.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("secret", "CSV_CONVERSION")]
    [Arguments("\"secret", "CSV_STRUCTURE")]
    public async Task PreservesCsvFailure(string input, string code)
    {
        using var files = await PartitionedFiles.CreateAsync();
        _ = await files.WriteAsync(Input, $"id\n{input}");
        var error = await Assert.That(() => files.QueryAsync("SELECT * FROM read_csv('rows.csv', header=true, columns={'id':'INTEGER'})")).Throws<FormatException>();
        await Assert.That(error!.Data[nameof(FileDiagnostic)]).IsEqualTo(new FileDiagnostic(code, Input, Second, Second, "1"));
    }

    /// <summary>Reports framing failures during inference and raw execution.</summary>
    /// <param name="reader">JSON function.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("read_ndjson")]
    [Arguments("read_ndjson_objects")]
    public async Task ReportsJsonFailure(string reader)
    {
        using var files = await PartitionedFiles.CreateAsync();
        _ = await files.WriteAsync("rows.json", "{}\n{secret}\n");
        var error = await Assert.That(() => files.QueryAsync($"SELECT * FROM {reader}('rows.json')")).Throws<JsonException>();
        var diagnostic = await Assert.That(error!.Data[nameof(FileDiagnostic)]).IsTypeOf<FileDiagnostic>();
        await Assert.That(diagnostic!.File).IsEqualTo("rows.json");
        await Assert.That(diagnostic.Code).IsEqualTo("JSON_STRUCTURE");
        await Assert.That(diagnostic.RecordNumber).IsEqualTo(Second);
        await Assert.That(diagnostic.PhysicalLine).IsEqualTo(Second);
        await Assert.That(diagnostic.ByteOffset).IsNotNull();
    }
}
