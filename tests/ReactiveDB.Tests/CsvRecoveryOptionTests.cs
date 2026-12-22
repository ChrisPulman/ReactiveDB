// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks SQL recovery option validation through the reader-bound CSV API.</summary>
public sealed class CsvRecoveryOptionTests
{
    /// <summary>Accepted row count.</summary>
    private const int ExpectedRows = 2;

    /// <summary>Last accepted identifier.</summary>
    private const int LastId = 2;

    /// <summary>Accepts boolean recovery flags and nonnegative integer limits.</summary>
    /// <param name="function">CSV reader alias.</param>
    /// <param name="options">Recovery settings.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("read_csv", "ignore_errors=true, null_padding=false, rejects_limit=0")]
    [Arguments("read_csv_auto", "ignore_errors=FALSE, null_padding=TRUE, rejects_limit=1")]
    [Arguments("read_csv_auto", "IGNORE_ERRORS=True, NULL_PADDING=False, REJECTS_LIMIT=9223372036854775807")]
    public async Task ValidOptions(string function, string options)
    {
        using var reader = new StringReader("id,name\n1,alpha\n");
        var sql = $"SELECT * FROM {function}('input', header=true, columns={{'id':'INTEGER','name':'VARCHAR'}}, {options})";
        var rows = await reader.QueryCsvAutoAsync(sql, default).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0]["id"]).IsEqualTo(1);
        await Assert.That(rows[0]["name"]).IsEqualTo("alpha");
    }

    /// <summary>Rejects invalid or repeated recovery options.</summary>
    /// <param name="options">Invalid recovery settings.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("ignore_errors=1")]
    [Arguments("ignore_errors='true'")]
    [Arguments("ignore_errors=perhaps")]
    [Arguments("null_padding=0")]
    [Arguments("null_padding='false'")]
    [Arguments("null_padding=perhaps")]
    [Arguments("ignore_errors=true, IGNORE_ERRORS=false")]
    [Arguments("null_padding=true, NULL_PADDING=false")]
    [Arguments("rejects_limit=1, REJECTS_LIMIT=2")]
    [Arguments("rejects_limit=-1")]
    [Arguments("rejects_limit=+1")]
    [Arguments("rejects_limit=1.0")]
    [Arguments("rejects_limit='1'")]
    [Arguments("rejects_limit=true")]
    [Arguments("rejects_limit=9223372036854775808")]
    public async Task InvalidOptions(string options)
    {
        using var reader = new StringReader("id,name\n1,alpha\n");
        await Assert.That(async () => await reader.QueryCsvAutoAsync($"SELECT * FROM read_csv_auto('input', {options})", default).ToArrayAsync()).Throws<FormatException>();
    }

    /// <summary>A zero reject limit permits multiple rejected records.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task ZeroRejectLimitIsUnlimited()
    {
        using var reader = new StringReader("id,name\n1,alpha\nbad,beta\ninvalid,gamma\n2,delta\n");
        const string sql = "SELECT * FROM read_csv_auto('input', header=true, columns={'id':'INTEGER','name':'VARCHAR'}, ignore_errors=true, rejects_limit=0)";
        var rows = await reader.QueryCsvAutoAsync(sql, default).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(ExpectedRows);
        await Assert.That(rows[0]["id"]).IsEqualTo(1);
        await Assert.That(rows[1]["id"]).IsEqualTo(LastId);
    }
}
