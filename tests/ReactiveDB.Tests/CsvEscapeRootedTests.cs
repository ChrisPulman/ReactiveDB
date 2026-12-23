// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks rooted CSV custom escapes and per-file skip behavior.</summary>
public sealed class CsvEscapeRootedTests
{
    /// <summary>File reader options with a custom escape before the quote option.</summary>
    private const string EscapeFirst = "escape='\\', quote='\"', header=true, skip=1, columns={'id':'INTEGER','text':'VARCHAR'}";

    /// <summary>Equivalent options in a different binding order.</summary>
    private const string QuoteFirst = "columns={'id':'INTEGER','text':'VARCHAR'}, skip=1, header=true, quote='\"', escape='\\'";

    /// <summary>Number of retained records across the glob.</summary>
    private const int RowCount = 2;

    /// <summary>Each file skips its preamble and header and replay preserves escaped field contents.</summary>
    /// <param name="reader">Rooted CSV table function.</param>
    /// <param name="reordered">Whether options appear in reversed order.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("read_csv", false)]
    [Arguments("read_csv", true)]
    [Arguments("read_csv_auto", false)]
    [Arguments("read_csv_auto", true)]
    public async Task GlobSkipHeaderAndEscapeReplay(string reader, bool reordered)
    {
        using var root = new TransferRoot();
        await File.WriteAllTextAsync(root.Combine("part-a.csv"), "preamble\nid,text\n1,\"a\\\"b,c\"\n");
        await File.WriteAllTextAsync(root.Combine("part-b.csv"), "another preamble\nid,text\n2,\"雪\\\"quoted\\\"\"\n");
        var sql = $"SELECT id, text FROM {reader}('part-*.csv', {(reordered ? QuoteFirst : EscapeFirst)}) ORDER BY id";
        var query = root.Database.QueryFilesSqlAsync(sql, CancellationToken.None);
        for (var pass = 0; pass < RowCount; pass++)
        {
            var rows = await query.ToArrayAsync();
            await Assert.That(rows.Length).IsEqualTo(RowCount);
            await Assert.That(rows[0]["id"]).IsEqualTo(1);
            await Assert.That(rows[1]["id"]).IsEqualTo(RowCount);
            await Assert.That(rows[0]["text"]).IsEqualTo("a\"b,c");
            await Assert.That(rows[1]["text"]).IsEqualTo("雪\"quoted\"");
        }
    }

    /// <summary>Disabling headers after a skip retains the first data record under declared names.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SkipWithoutHeaderRetainsFirstDataRow()
    {
        using var root = new TransferRoot();
        await File.WriteAllTextAsync(root.Combine("data.csv"), "preamble\n1,\"a\\\"b\"\n");
        const string sql = "SELECT text FROM read_csv('data.csv', skip=1, header=false, escape='\\', columns={'id':'INTEGER','text':'VARCHAR'})";
        var row = await root.Database.QueryFilesSqlAsync(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["text"]).IsEqualTo("a\"b");
    }
}
