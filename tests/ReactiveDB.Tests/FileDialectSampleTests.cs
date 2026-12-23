// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks file-backed CSV schema sampling and replay.</summary>
public sealed class FileDialectSampleTests
{
    /// <summary>Common CSV fixture file name.</summary>
    private const string FileName = "rows.csv";

    /// <summary>First generated headerless column name.</summary>
    private const string FirstColumn = "column0";

    /// <summary>A headerless first record counts toward the sample and remains in the output.</summary>
    /// <param name="function">CSV table function name.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("read_csv")]
    [Arguments("read_csv_auto")]
    public async Task HeaderlessSample_ReplaysFirstRecord(string function)
    {
        using var root = new TransferRoot();
        await File.WriteAllTextAsync(root.Combine(FileName), "1,alpha\n2,beta\n");
        var sql = $"SELECT column0, column1 FROM {function}('rows.csv', header=false, sample_size=1) ORDER BY column0";
        var rows = await root.Database.QueryFilesSqlAsync(sql, CancellationToken.None).ToArrayAsync();
        const int expectedCount = 2;
        const long second = 2;
        await Assert.That(rows.Length).IsEqualTo(expectedCount);
        await Assert.That(rows[0][FirstColumn]).IsEqualTo(1L);
        await Assert.That(rows[0]["column1"]).IsEqualTo("alpha");
        await Assert.That(rows[1][FirstColumn]).IsEqualTo(second);
        await Assert.That(rows[1]["column1"]).IsEqualTo("beta");

        await File.WriteAllTextAsync(root.Combine("late.csv"), "1,alpha\nbad,rejected\n2,beta\n");
        var lateSql = $"SELECT column0 FROM {function}('late.csv', header=false, sample_size=1, ignore_errors=true)";
        var lateRows = await root.Database.QueryFilesSqlAsync(lateSql, CancellationToken.None).ToArrayAsync();
        await Assert.That(lateRows.Length).IsEqualTo(expectedCount);
        await Assert.That(lateRows[0][FirstColumn]).IsEqualTo(1L);
        await Assert.That(lateRows[1][FirstColumn]).IsEqualTo(second);
    }

    /// <summary>A late incompatible value fails a narrow sample but widens a larger sample to text.</summary>
    /// <param name="function">CSV table function name.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("read_csv")]
    [Arguments("read_csv_auto")]
    public async Task SampleBound_DeterminesSchema(string function)
    {
        using var root = new TransferRoot();
        await File.WriteAllTextAsync(root.Combine(FileName), "id\n1\nbad\n2\n");
        var narrow = $"SELECT id FROM {function}('rows.csv', header=true, sample_size=1)";
        await Assert.That(async () => await root.Database.QueryFilesSqlAsync(narrow, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
        var wide = $"SELECT id FROM {function}('rows.csv', header=true, sample_size=3)";
        var rows = await root.Database.QueryFilesSqlAsync(wide, CancellationToken.None).ToArrayAsync();
        const int expectedCount = 3;
        const int last = 2;
        await Assert.That(rows.Length).IsEqualTo(expectedCount);
        await Assert.That(rows[0]["id"]).IsEqualTo("1");
        await Assert.That(rows[1]["id"]).IsEqualTo("bad");
        await Assert.That(rows[last]["id"]).IsEqualTo("2");
    }

    /// <summary>Skipping late conversion errors preserves the inferred type and continues with valid records.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SampleBound_IgnoreErrorsSkipsLateInvalidRow()
    {
        using var root = new TransferRoot();
        await File.WriteAllTextAsync(root.Combine(FileName), "id\n1\nbad\n2\n");
        const string sql = "SELECT id FROM read_csv_auto('rows.csv', header=true, sample_size=1, ignore_errors=true)";
        var rows = await root.Database.QueryFilesSqlAsync(sql, CancellationToken.None).ToArrayAsync();
        const int expectedCount = 2;
        const long second = 2;
        await Assert.That(rows.Length).IsEqualTo(expectedCount);
        await Assert.That(rows[0]["id"]).IsEqualTo(1L);
        await Assert.That(rows[1]["id"]).IsEqualTo(second);
    }

    /// <summary>A null-only sampled column defaults to text and retains later values without re-inference.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SampleBound_NullOnlyColumnDefaultsToText()
    {
        using var root = new TransferRoot();
        await File.WriteAllTextAsync(root.Combine(FileName), "id,value\n1,\n2,42\n");
        const string sql = "SELECT id, value FROM read_csv_auto('rows.csv', header=true, sample_size=1) ORDER BY id";
        var rows = await root.Database.QueryFilesSqlAsync(sql, CancellationToken.None).ToArrayAsync();
        const int expectedCount = 2;
        const long second = 2;
        await Assert.That(rows.Length).IsEqualTo(expectedCount);
        await Assert.That(rows[0]["id"]).IsEqualTo(1L);
        await Assert.That(rows[0]["value"]).IsNull();
        await Assert.That(rows[1]["id"]).IsEqualTo(second);
        await Assert.That(rows[1]["value"]).IsEqualTo("42");
    }
}
