// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks custom CSV quoting through rooted file queries.</summary>
public sealed class FileDialectQuoteTests
{
    /// <summary>Decoded value column.</summary>
    private const string ValueColumn = "value";

    /// <summary>Reads embedded delimiters, newlines, doubled quotes and quoted empty fields.</summary>
    /// <param name="function">CSV reader alias.</param>
    /// <param name="separator">Delimiter option alias.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("read_csv", "delim")]
    [Arguments("read_csv", "sep")]
    [Arguments("read_csv", "delimiter")]
    [Arguments("read_csv_auto", "delim")]
    [Arguments("read_csv_auto", "sep")]
    [Arguments("read_csv_auto", "delimiter")]
    public async Task CustomQuotePreservesFields(string function, string separator)
    {
        const int second = 2;
        const int third = 3;
        const int fourth = 4;
        const int count = 5;
        using var root = new TransferRoot();
        await File.WriteAllTextAsync(root.Combine("quoted.csv"), "id;value\n1;|alpha;beta|\n2;|a||b|\n3;|first\nsecond|\n4;|can't|\n5;||\n", CancellationToken.None);
        var sql = $"SELECT id, value FROM {function}('quoted.csv', header=true, all_varchar=true, {separator}=';', quote='|') ORDER BY id";
        var rows = await root.Database.QueryFilesSqlAsync(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(count);
        await Assert.That(rows[0][ValueColumn]).IsEqualTo("alpha;beta");
        await Assert.That(rows[1][ValueColumn]).IsEqualTo("a|b");
        await Assert.That(rows[second][ValueColumn]).IsEqualTo("first\nsecond");
        await Assert.That(rows[third][ValueColumn]).IsEqualTo("can't");
        await Assert.That(rows[fourth][ValueColumn]).IsEqualTo(string.Empty);
    }

    /// <summary>Decodes SQL-escaped apostrophes in both the path and quote option.</summary>
    /// <param name="function">CSV reader alias.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("read_csv")]
    [Arguments("read_csv_auto")]
    public async Task ApostropheQuoteAndPath(string function)
    {
        const int count = 2;
        using var root = new TransferRoot();
        await File.WriteAllTextAsync(root.Combine("author's.csv"), "id;value\n1;'can''t;go'\n2;'one\ntwo'\n", CancellationToken.None);
        var sql = $"SELECT id, value FROM {function}('author''s.csv', header=true, all_varchar=true, delimiter=';', quote='''') ORDER BY id";
        var rows = await root.Database.QueryFilesSqlAsync(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(count);
        await Assert.That(rows[0][ValueColumn]).IsEqualTo("can't;go");
        await Assert.That(rows[1][ValueColumn]).IsEqualTo("one\ntwo");
    }

    /// <summary>Rejects malformed or conflicting quote and delimiter settings.</summary>
    /// <param name="options">Invalid SQL options.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("quote=''")]
    [Arguments("quote='||'")]
    [Arguments("quote=pipe")]
    [Arguments("quote='|', quote='|'")]
    [Arguments("delim=';', delimiter=';'")]
    [Arguments("sep=';', delimiter=';'")]
    public async Task InvalidOptions(string options)
    {
        using var root = new TransferRoot();
        await File.WriteAllTextAsync(root.Combine("data.csv"), "id,value\n1,ok\n", CancellationToken.None);
        var sql = $"SELECT * FROM read_csv('data.csv', {options})";
        await Assert.That(async () => await root.Database.QueryFilesSqlAsync(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
    }

    /// <summary>Rejects malformed custom-quoted CSV rather than emitting partial records.</summary>
    /// <param name="content">Malformed CSV text.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("id;value\n1;|unterminated\n")]
    [Arguments("id;value\n1;ab|cd\n")]
    [Arguments("id;value\n1;|closed|extra\n")]
    public async Task InvalidQuotedInput(string content)
    {
        using var root = new TransferRoot();
        await File.WriteAllTextAsync(root.Combine("bad.csv"), content, CancellationToken.None);
        const string sql = "SELECT * FROM read_csv_auto('bad.csv', header=true, delimiter=';', quote='|')";
        await Assert.That(async () => await root.Database.QueryFilesSqlAsync(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
    }
}
