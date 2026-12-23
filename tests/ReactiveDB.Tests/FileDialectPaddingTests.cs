// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;

namespace ReactiveDB.Tests;

/// <summary>Checks rooted CSV null padding across inference and streaming boundaries.</summary>
public sealed class FileDialectPaddingTests
{
    /// <summary>CSV fixture filename.</summary>
    private const string Filename = "padded.csv";

    /// <summary>Bounded inference prefix row count.</summary>
    private const int SampleRows = 256;

    /// <summary>Padded trailing column.</summary>
    private const string Amount = "amount";

    /// <summary>Identifier column.</summary>
    private const string Id = "id";

    /// <summary>Both sampled short rows and late short rows preserve inferred numeric columns.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task PadsInferencePrefixAndStreamingTail()
    {
        using var root = new TransferRoot();
        var text = new StringBuilder("id,amount\n1\n");
        for (var index = 1; index < SampleRows; index++)
        {
            _ = text.Append("2,7\n");
        }

        _ = text.Append("3\n");
        await File.WriteAllTextAsync(root.Combine(Filename), text.ToString());
        var rows = await root.Database.QueryFilesSqlAsync(
            "SELECT id,amount FROM read_csv_auto('padded.csv',header=true,null_padding=true)",
            CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(SampleRows + 1);
        await Assert.That(rows[0][Id]).IsEqualTo(1L);
        await Assert.That(rows[0][Amount]).IsNull();
        const long presentAmount = 7;
        await Assert.That(rows[1][Amount]).IsEqualTo(presentAmount);
        const long tailId = 3;
        await Assert.That(rows[^1][Id]).IsEqualTo(tailId);
        await Assert.That(rows[^1][Amount]).IsNull();
    }

    /// <summary>Declared headerless width applies before reading the first short record.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task HeaderlessShortFirstRecord()
    {
        using var root = new TransferRoot();
        await File.WriteAllTextAsync(root.Combine(Filename), "1\n2,7\n");
        const string sql = "SELECT id,amount FROM read_csv('padded.csv',header=false,null_padding=true,columns={'id':'INTEGER','amount':'INTEGER'})";
        var rows = await root.Database.QueryFilesSqlAsync(sql, CancellationToken.None).ToArrayAsync();
        const int expectedRows = 2;
        const int expectedAmount = 7;
        await Assert.That(rows.Length).IsEqualTo(expectedRows);
        await Assert.That(rows[0][Id]).IsEqualTo(1);
        await Assert.That(rows[0][Amount]).IsNull();
        await Assert.That(rows[1][Amount]).IsEqualTo(expectedAmount);
    }

    /// <summary>Explicit column names override a same-width physical header by position.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DeclaredNamesReplaceSourceHeader()
    {
        using var root = new TransferRoot();
        await File.WriteAllTextAsync(root.Combine(Filename), "id,wrong\n1,7\n");
        const string sql = "SELECT amount FROM read_csv('padded.csv',header=true,null_padding=true,columns={'id':'INTEGER','amount':'INTEGER'})";
        var row = await root.Database.QueryFilesSqlAsync(sql, CancellationToken.None).SingleAsync();
        const int expected = 7;
        await Assert.That(row[Amount]).IsEqualTo(expected);
    }

    /// <summary>Padding never permits overwide data or invalid declared headers.</summary>
    /// <param name="content">Malformed CSV.</param>
    /// <param name="options">Reader settings.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("id,amount\n1,7,extra\n", "header=true,null_padding=true")]
    [Arguments("1,7,extra\n", "header=false,null_padding=true,columns={'id':'INTEGER','amount':'INTEGER'}")]
    [Arguments("id\n1\n", "header=true,null_padding=true,columns={'id':'INTEGER','amount':'INTEGER'}")]
    [Arguments("id,amount,extra\n1,7\n", "header=true,null_padding=true,columns={'id':'INTEGER','amount':'INTEGER'}")]
    [Arguments("id,amount\n1\n", "header=true,null_padding=false")]
    public async Task StrictWidthsAndHeaders(string content, string options)
    {
        using var root = new TransferRoot();
        await File.WriteAllTextAsync(root.Combine(Filename), content);
        await Assert.That(async () => await root.Database.QueryFilesSqlAsync(
            $"SELECT * FROM read_csv('padded.csv',{options})",
            CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
    }
}
