// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks file-backed CSV SQL scans and bounded inference.</summary>
public sealed class FileCsvTests
{
    /// <summary>Number of data rows in the inference sample.</summary>
    private const int SampleRows = 256;

    /// <summary>Explicit CSV field declarations.</summary>
    private const string Columns = "{'id':'INTEGER','name':'VARCHAR'}";

    /// <summary>Quoted value field name.</summary>
    private const string ValueColumn = "value";

    /// <summary>Reads all matching files, skips each header and applies typed SQL predicates.</summary>
    /// <param name="function">CSV table function name.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("read_csv")]
    [Arguments("read_csv_auto")]
    public async Task GlobAndHeaders(string function)
    {
        using var root = new TransferRoot();
        await File.WriteAllTextAsync(root.Combine("a.csv"), "id,name\n1,alpha\n2,beta\n");
        await File.WriteAllTextAsync(root.Combine("b.csv"), "id,name\n3,gamma\n");
        const int expectedRows = 2;
        const long second = 2;
        const long third = 3;
        var sql = $"SELECT id, name FROM {function}('*.csv', header=true) WHERE id >= 2 ORDER BY id";
        var rows = await root.Database.QueryFilesSqlAsync(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(expectedRows);
        await Assert.That(rows[0]["id"]).IsEqualTo(second);
        await Assert.That(rows[0]["name"]).IsEqualTo("beta");
        await Assert.That(rows[1]["id"]).IsEqualTo(third);
        await Assert.That(rows[1]["name"]).IsEqualTo("gamma");
    }

    /// <summary>Reads a custom delimiter, distinguishes null from quoted empty and preserves text types.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task AllVarcharAndQuotedFields()
    {
        using var root = new TransferRoot();
        await File.WriteAllTextAsync(root.Combine("values.csv"), "id;value\n1;\"hello;world\"\n2;\n3;\"\"\n4;\"a\"\"b\"\n");
        const int expectedRows = 4;
        var rows = await root.Database.QueryFilesSqlAsync(
            "SELECT id, value FROM read_csv('values.csv', header=true, all_varchar=true, delim=';') ORDER BY id",
            CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(expectedRows);
        await Assert.That(rows[0]["id"]).IsEqualTo("1");
        await Assert.That(rows[0][ValueColumn]).IsEqualTo("hello;world");
        await Assert.That(rows[1][ValueColumn]).IsNull();
        await Assert.That(rows[2][ValueColumn]).IsEqualTo(string.Empty);
        await Assert.That(rows[3][ValueColumn]).IsEqualTo("a\"b");
    }

    /// <summary>Generates column names without a header and infers numeric and text columns.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task HeaderlessInput()
    {
        using var root = new TransferRoot();
        await File.WriteAllTextAsync(root.Combine("rows.csv"), "1,alpha\n2,beta\n");
        var rows = await root.Database.QueryFilesSqlAsync("SELECT column0, column1 FROM read_csv_auto('rows.csv', header=false) ORDER BY column0", CancellationToken.None).ToArrayAsync();
        const int expectedRows = 2;
        await Assert.That(rows.Length).IsEqualTo(expectedRows);
        await Assert.That(rows[0]["column0"]).IsEqualTo(1L);
        await Assert.That(rows[1]["column1"]).IsEqualTo("beta");
    }

    /// <summary>Uses explicit names and types while consuming only the requested header.</summary>
    /// <param name="function">CSV table function name.</param>
    /// <param name="header">Whether the file has a header record.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("read_csv", true)]
    [Arguments("read_csv_auto", false)]
    public async Task ExplicitColumns(string function, bool header)
    {
        using var root = new TransferRoot();
        var text = header ? "ignored,heading\n1,alpha\n2,beta\n" : "1,alpha\n2,beta\n";
        await File.WriteAllTextAsync(root.Combine("typed.csv"), text);
        var sql = $"SELECT id, name FROM {function}('typed.csv', header={header.ToString().ToLowerInvariant()}, columns={Columns}) ORDER BY id";
        var rows = await root.Database.QueryFilesSqlAsync(sql, CancellationToken.None).ToArrayAsync();
        const int expectedRows = 2;
        const int second = 2;
        await Assert.That(rows.Length).IsEqualTo(expectedRows);
        await Assert.That(rows[0]["id"]).IsEqualTo(1);
        await Assert.That(rows[0]["name"]).IsEqualTo("alpha");
        await Assert.That(rows[1]["id"]).IsEqualTo(second);
        await Assert.That(rows[1]["name"]).IsEqualTo("beta");
    }

    /// <summary>Rejects invalid declared schemas and values that cannot be converted.</summary>
    /// <param name="columns">SQL column declaration map.</param>
    /// <param name="content">CSV fixture.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(Columns, "id,name\ninvalid,alpha\n")]
    [Arguments(Columns, "id,name\n2147483648,alpha\n")]
    [Arguments("{'id':'UNKNOWN','name':'VARCHAR'}", "id,name\n1,alpha\n")]
    [Arguments("{'id':'INTEGER','ID':'VARCHAR'}", "id,name\n1,alpha\n")]
    [Arguments("{}", "id,name\n1,alpha\n")]
    public async Task ExplicitColumnsRejectInvalidInput(string columns, string content)
    {
        using var root = new TransferRoot();
        await File.WriteAllTextAsync(root.Combine("invalid.csv"), content);
        var sql = $"SELECT * FROM read_csv('invalid.csv', header=true, columns={columns})";
        await Assert.That(async () => await root.Database.QueryFilesSqlAsync(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
    }

    /// <summary>Samples exactly the bounded prefix and rejects later values incompatible with its inferred type.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SampleBoundary()
    {
        using var root = new TransferRoot();
        var prefix = string.Concat(Enumerable.Repeat("1\n", SampleRows - 1));
        await File.WriteAllTextAsync(root.Combine("within.csv"), $"id\n{prefix}text\n");
        await File.WriteAllTextAsync(root.Combine("after.csv"), $"id\n{prefix}1\ntext\n");
        var rows = await root.Database.QueryFilesSqlAsync("SELECT id FROM read_csv_auto('within.csv', header=true)", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(SampleRows);
        await Assert.That(rows[^1]["id"]).IsEqualTo("text");
        await Assert.That(async () => await root.Database.QueryFilesSqlAsync("SELECT id FROM read_csv_auto('after.csv', header=true)", CancellationToken.None).ToArrayAsync())
            .Throws<FormatException>();
    }

    /// <summary>Rejects invalid quoting and inconsistent row widths.</summary>
    /// <param name="content">Malformed CSV.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("id,name\n1,\"unterminated\n")]
    [Arguments("id,name\n1,alpha,extra\n")]
    public async Task MalformedInput(string content)
    {
        using var root = new TransferRoot();
        await File.WriteAllTextAsync(root.Combine("bad.csv"), content);
        await Assert.That(async () => await root.Database.QueryFilesSqlAsync("SELECT * FROM read_csv('bad.csv', header=true)", CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
    }
}
