// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks host limits on decoded CSV records and retained schema samples.</summary>
public sealed class FileTextBudgetTests
{
    /// <summary>CSV file.</summary>
    private const string Input = "rows.csv";

    /// <summary>Two accepted rows.</summary>
    private const int RowCount = 2;

    /// <summary>Small sample.</summary>
    private const int SmallLimit = 2;

    /// <summary>Comment length.</summary>
    private const int CommentLength = 4;

    /// <summary>Prefix limit.</summary>
    private const int PrefixLimit = 5;

    /// <summary>Negative host limits are rejected before reading.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsNegativeLimits()
    {
        await Assert.That(static () => new FileQueryOptions(0) { MaxRecordCharacters = -1 }).Throws<ArgumentOutOfRangeException>();
        await Assert.That(static () => new FileQueryOptions(0) { MaxBufferedCharacters = -1 }).Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>Record limits apply to quoted newlines and cannot be bypassed by error skipping.</summary>
    /// <param name="data">CSV input.</param>
    /// <param name="limit">Character limit.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("v\n\"a\nb\"\n", 5)]
    [Arguments("v\nabc\n", 3)]
    [Arguments("v\n", 0)]
    public async Task RejectsOversizedRecord(string data, int limit)
    {
        using var root = new TransferRoot();
        await File.WriteAllTextAsync(root.Combine(Input), data);
        var options = new FileQueryOptions(0) { MaxRecordCharacters = limit };
        const string sql = "SELECT * FROM read_csv('rows.csv', header=true, auto_detect=false, ignore_errors=true)";
        await Assert.That(async () => await root.Database.QueryFilesSqlAsync(sql, options, CancellationToken.None).ToArrayAsync()).Throws<IOException>();
    }

    /// <summary>CRLF, comments and final records reset the logical record counter.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task AcceptsExactRecordBoundary()
    {
        using var root = new TransferRoot();
        await File.WriteAllTextAsync(root.Combine(Input), "v\r\n#aa\r\na\r\nb");
        var options = new FileQueryOptions(0) { MaxRecordCharacters = CommentLength, MaxBufferedCharacters = SmallLimit };
        const string sql = "SELECT * FROM read_csv('rows.csv', header=true, auto_detect=false, comment='#')";
        var rows = await root.Database.QueryFilesSqlAsync(sql, options, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(RowCount);
        await Assert.That(rows[0]["v"]).IsEqualTo("a");
        await Assert.That(rows[1]["v"]).IsEqualTo("b");
    }

    /// <summary>Schema replay charges all fields and null fields consume no text payload.</summary>
    /// <param name="header">Whether the input has a header.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task RejectsOversizedReplayPrefix(bool header)
    {
        using var root = new TransferRoot();
        await File.WriteAllTextAsync(root.Combine(Input), $"{(header ? "a,b\n" : string.Empty)}ab,\ncd,ef\n");
        var options = new FileQueryOptions(0) { MaxBufferedCharacters = PrefixLimit };
        var sql = $"SELECT * FROM read_csv('rows.csv', header={header.ToString().ToLowerInvariant()}, auto_detect=false)";
        await Assert.That(async () => await root.Database.QueryFilesSqlAsync(sql, options, CancellationToken.None).ToArrayAsync()).Throws<IOException>();
    }

    /// <summary>A first headerless record is charged even when inference is bypassed.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsOversizedFirstTextRecord()
    {
        using var root = new TransferRoot();
        await File.WriteAllTextAsync(root.Combine(Input), "abc");
        var options = new FileQueryOptions(0) { MaxBufferedCharacters = SmallLimit };
        const string sql = "SELECT * FROM read_csv('rows.csv', header=false, all_varchar=true, auto_detect=false)";
        await Assert.That(async () => await root.Database.QueryFilesSqlAsync(sql, options, CancellationToken.None).ToArrayAsync()).Throws<IOException>();
    }

    /// <summary>Empty and null fields fit a zero decoded payload budget.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task AcceptsZeroPayloadBudget()
    {
        using var root = new TransferRoot();
        await File.WriteAllTextAsync(root.Combine(Input), "a,b\n,\n\"\",\n");
        var options = new FileQueryOptions(0) { MaxBufferedCharacters = 0 };
        const string sql = "SELECT * FROM read_csv('rows.csv', header=true, auto_detect=false)";
        var rows = await root.Database.QueryFilesSqlAsync(sql, options, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(RowCount);
        await Assert.That(rows[0]["a"]).IsNull();
        await Assert.That(rows[1]["a"]).IsEqualTo(string.Empty);
    }

    /// <summary>A configured record bound stops separator-only input before the unfinished row is materialized.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsWideUnfinishedRecordAtCharacterBoundary()
    {
        const int limit = 32;
        var parser = new Csv.Parser(new CsvOptions(',', '"') { MaxRecordCharacters = limit });
        for (var index = 0; index < limit; index++)
        {
            await Assert.That(parser.Push(',')).IsNull();
        }

        await Assert.That(parser.Completed).IsEqualTo(0L);
        await Assert.That(() => parser.Push(',')).Throws<IOException>();
        await Assert.That(parser.Completed).IsEqualTo(0L);
    }

    /// <summary>Many empty fields remain accepted because the replay budget counts text payload.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task AcceptsWideEmptyRecordWithZeroReplayPayloadBudget()
    {
        const int separators = 256;
        using var root = new TransferRoot();
        await File.WriteAllTextAsync(root.Combine(Input), new string(',', separators));
        var options = new FileQueryOptions(0) { MaxBufferedCharacters = 0 };
        const string sql = "SELECT * FROM read_csv('rows.csv', header=false, auto_detect=false)";
        var rows = await root.Database.QueryFilesSqlAsync(sql, options, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0].Count).IsEqualTo(separators + 1);
        foreach (var value in rows[0].Values)
        {
            await Assert.That(value).IsNull();
        }
    }

    /// <summary>JSON sample payloads share the host replay bound.</summary>
    /// <param name="limit">Retained source text bound.</param>
    /// <param name="fails">Whether the combined two records exceed the bound.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(13, true)]
    [Arguments(14, false)]
    public async Task BoundsJsonReplayPrefix(int limit, bool fails)
    {
        using var root = new TransferRoot();
        await File.WriteAllTextAsync(root.Combine("rows.json"), "{\"v\":1}\n{\"v\":2}\n");
        var options = new FileQueryOptions(0) { MaxBufferedCharacters = limit };
        const string sql = "SELECT * FROM read_ndjson('rows.json')";
        if (fails)
        {
            await Assert.That(async () => await root.Database.QueryFilesSqlAsync(sql, options, CancellationToken.None).ToArrayAsync()).Throws<IOException>();
        }
        else
        {
            var rows = await root.Database.QueryFilesSqlAsync(sql, options, CancellationToken.None).ToArrayAsync();
            await Assert.That(rows.Length).IsEqualTo(RowCount);
        }
    }
}
