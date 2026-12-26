// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks configured date and timestamp layouts for inferred and declared CSV columns.</summary>
public sealed class CsvDateFormatTests
{
    /// <summary>Reads values with the configured layouts.</summary>
    /// <param name="content">File text.</param>
    /// <param name="options">Reader options.</param>
    /// <param name="expected">Formatted rows.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("d\n03/02/2026\n", "dateformat='%d/%m/%Y'", "d=DateOnly:2026-02-03")]
    [Arguments("d\n20260203\n\n", "dateformat='%Y%m%d'", "d=DateOnly:2026-02-03|d=null")]
    [Arguments("d\n20260203\n20269999\n", "dateformat='%Y%m%d'", "d=Int64:20260203|d=Int64:20269999")]
    [Arguments("d\n2026-02-03\n", "dateformat='%d/%m/%Y'", "d=DateTime:2026-02-03T00:00:00")]
    [Arguments("d\n03/02/2026 04:05\n", "timestampformat='%d/%m/%Y %H:%M'", "d=DateTime:2026-02-03T04:05:00")]
    [Arguments("d\n2026-02-03 04:05:06\n", "timestampformat='%d/%m/%Y'", "d='2026-02-03 04:05:06'")]
    [Arguments("d\n2026-02-03 04:05 +02:00\n", "timestampformat='%Y-%m-%d %H:%M %z'", "d=DateTimeOffset:2026-02-03T02:05:00+00:00")]
    [Arguments("d\n03/02/2026\n", "dateformat='%d/%m/%Y', timestampformat='%d/%m/%Y'", "d=DateOnly:2026-02-03")]
    [Arguments("d\n03/02/2026\n", "dateformat='%d/%m/%Y', all_varchar=true", "d='03/02/2026'")]
    [Arguments("d,n\n03/02/2026,7\n", "dateformat='%d/%m/%Y', types={'D':'date'}", "d=DateOnly:2026-02-03;n=Int64:7")]
    [Arguments("a,b\n1/2/2026,1/2/2026\n", "timestampformat='%-d/%-m/%Y', columns={'a':'DATETIME','b':'TIMESTAMP'}", "a=DateTime:2026-02-01T00:00:00;b=DateTime:2026-02-01T00:00:00")]
    [Arguments("a\n2026-02-03\n", "timestampformat='%d/%m/%Y', types={'a':'DATE'}", "a=DateOnly:2026-02-03")]
    [Arguments("d\n03/02/2026\n2026-02-03\n", "dateformat='%d/%m/%Y', types={'d':'DATE'}, ignore_errors=true", "d=DateOnly:2026-02-03")]
    public async Task ReadsConfiguredLayouts(string content, string options, string expected) =>
        await Assert.That(await CsvOptionFile.ReadAsync(content, options)).IsEqualTo(expected);

    /// <summary>List columns keep their own notation.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ListColumnsIgnoreTheLayout()
    {
        await using var stream = new MemoryStream("a\n\"[2026-02-03 00:00:00]\"\n"u8.ToArray());
        var options = SqlFileOptions.Parse("'data.csv', timestampformat='%d/%m/%Y', types={'a':'TIMESTAMP[]'}, ignore_errors=true");
        var data = await SqlFileCsv.ReadAsync(stream, options, CancellationToken.None);
        await Assert.That(data.Types[0]).IsEqualTo("TIMESTAMP[]");
    }

    /// <summary>Fails when a value does not match, without printing the value.</summary>
    /// <param name="options">Reader options.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("dateformat='%d/%m/%Y', types={'d':'DATE'}")]
    [Arguments("timestampformat='%d/%m/%Y', types={'d':'TIMESTAMP'}")]
    [Arguments("dateformat='%d/%m/%Y', sample_size=1")]
    [Arguments("timestampformat='%d/%m/%Y', sample_size=1")]
    public async Task MismatchFails(string options)
    {
        var error = await Assert.That(async () => await CsvOptionFile.ReadAsync("d\n03/02/2026\n2026-02-31\n", options)).Throws<FormatException>();
        await Assert.That(error!.Message).DoesNotContain("2026");
    }
}
