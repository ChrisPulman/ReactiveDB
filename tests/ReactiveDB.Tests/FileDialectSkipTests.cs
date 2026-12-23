// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Row = System.Collections.Generic.IReadOnlyDictionary<string, object?>;

namespace ReactiveDB.Tests;

/// <summary>Checks that file-backed CSV skips logical records before interpreting headers.</summary>
public sealed class FileDialectSkipTests
{
    /// <summary>The declared CSV schema.</summary>
    private const string Columns = "{'id':'INTEGER','name':'VARCHAR'}";

    /// <summary>The identifier column.</summary>
    private const string Id = "id";

    /// <summary>The name column.</summary>
    private const string Name = "name";

    /// <summary>The number of rows in a two-record fixture.</summary>
    private const int ExpectedRows = 2;

    /// <summary>The second record identifier.</summary>
    private const int SecondId = 2;

    /// <summary>Skips whole records, including a quoted multiline record, before the header.</summary>
    /// <param name="function">CSV table function.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("read_csv")]
    [Arguments("read_csv_auto")]
    public async Task SkipsMultilineRecordsBeforeHeader(string function)
    {
        using var root = new TransferRoot();
        await File.WriteAllTextAsync(root.Combine("header.csv"), "\"ignored\ncontinued\",extra\nignored,also ignored\nid,name\n1,alpha\n2,beta\n");
        var sql = $"SELECT id, name FROM {function}('header.csv', skip=2, header=true, columns={Columns}) ORDER BY id";
        var rows = await root.Database.QueryFilesSqlAsync(sql, CancellationToken.None).ToArrayAsync();
        await CheckRowsAsync(rows);
    }

    /// <summary>Headerless scans keep the first record following the skipped prefix.</summary>
    /// <param name="function">CSV table function.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("read_csv")]
    [Arguments("read_csv_auto")]
    public async Task SkipsBeforeHeaderlessData(string function)
    {
        using var root = new TransferRoot();
        await File.WriteAllTextAsync(root.Combine("headerless.csv"), "\"discard\nrecord\",ignored\n1,alpha\n2,beta\n");
        var sql = $"SELECT id, name FROM {function}('headerless.csv', skip=1, header=false, columns={Columns}) ORDER BY id";
        var rows = await root.Database.QueryFilesSqlAsync(sql, CancellationToken.None).ToArrayAsync();
        await CheckRowsAsync(rows);
    }

    /// <summary>Declared columns remain bindable when the skip consumes all input.</summary>
    /// <param name="function">CSV table function.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("read_csv")]
    [Arguments("read_csv_auto")]
    public async Task DeclaredColumnsWithNoRemainingRecords(string function)
    {
        using var root = new TransferRoot();
        await File.WriteAllTextAsync(root.Combine("empty.csv"), "discarded\n");
        var sql = $"SELECT id, name FROM {function}('empty.csv', skip=3, header=true, columns={Columns})";
        var rows = await root.Database.QueryFilesSqlAsync(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(0);
    }

    /// <summary>Each matching file skips its own prefix before consuming its own header.</summary>
    /// <param name="function">CSV table function.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("read_csv")]
    [Arguments("read_csv_auto")]
    public async Task SkipsPrefixInEveryFile(string function)
    {
        using var root = new TransferRoot();
        await File.WriteAllTextAsync(root.Combine("a.csv"), "first prefix\nid,name\n1,alpha\n");
        await File.WriteAllTextAsync(root.Combine("b.csv"), "\"second\nprefix\"\nid,name\n2,beta\n");
        var sql = $"SELECT id, name FROM {function}('*.csv', skip=1, header=true, columns={Columns}) ORDER BY id";
        var rows = await root.Database.QueryFilesSqlAsync(sql, CancellationToken.None).ToArrayAsync();
        await CheckRowsAsync(rows);
    }

    /// <summary>Checks both retained rows after sorting by identifier.</summary>
    /// <param name="rows">Rows returned by the scan.</param>
    /// <returns>Assertion completion.</returns>
    private static async Task CheckRowsAsync(Row[] rows)
    {
        await Assert.That(rows.Length).IsEqualTo(ExpectedRows);
        await Assert.That(rows[0][Id]).IsEqualTo(1);
        await Assert.That(rows[0][Name]).IsEqualTo("alpha");
        await Assert.That(rows[1][Id]).IsEqualTo(SecondId);
        await Assert.That(rows[1][Name]).IsEqualTo("beta");
    }
}
