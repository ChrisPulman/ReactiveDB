// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks quoted relation operands in description commands.</summary>
public sealed class SqlQuotedDescriptionTests
{
    /// <summary>Shared column_name token.</summary>
    private const string NameField = "column_name";

    /// <summary>Ordinary quoted and schema-qualified names resolve the intended primary relation.</summary>
    /// <param name="command">Description command.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SHOW \"sample\"")]
    [Arguments("DESC \"sample\"")]
    [Arguments("DESCRIBE \"sample\"")]
    [Arguments("SHOW \"main\".\"sample\"")]
    [Arguments("DESC main.\"sample\"")]
    [Arguments("DESCRIBE \"main\".sample")]
    public async Task QuotedNamesResolve(string command)
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE sample (id INTEGER PRIMARY KEY)", CancellationToken.None);
        var row = await database.Current.QuerySql(command, CancellationToken.None).SingleAsync();
        await Assert.That(row[NameField]).IsEqualTo("id");
        await Assert.That(row["key"]).IsEqualTo("PRI");
    }

    /// <summary>Malformed operands cannot append executable statements or alter the catalog.</summary>
    /// <param name="command">Malformed description.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SHOW \"sample")]
    [Arguments("DESC \"\"")]
    [Arguments("DESCRIBE \"main\".")]
    [Arguments("SHOW \"sample\" extra")]
    [Arguments("DESC \"sample\"; DROP TABLE sample")]
    [Arguments("DESCRIBE \"sample\" WHERE 1 = 1")]
    public async Task MalformedOperandsFail(string command)
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE sample (id INTEGER)", CancellationToken.None);
        await Assert.That(async () => await database.Current.QuerySql(command, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
        var row = await database.Current.QuerySql("DESC sample", CancellationToken.None).SingleAsync();
        await Assert.That(row[NameField]).IsEqualTo("id");
    }

    /// <summary>Escaped quotes and literal dots remain inside their identifier instead of changing qualification.</summary>
    /// <param name="command">Valid quoted missing name.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SHOW \"main.sample\"")]
    [Arguments("DESC \"ma\"\"in\".\"sample\"")]
    [Arguments("DESCRIBE \"sam\"\"ple\"")]
    [Arguments("SHOW \"sample; DROP TABLE sample\"")]
    public async Task LiteralPunctuationCannotMisresolve(string command)
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE sample (id INTEGER)", CancellationToken.None);
        await Assert.That(async () => await database.Current.QuerySql(command, CancellationToken.None).ToArrayAsync()).Throws<KeyNotFoundException>();
        var row = await database.Current.QuerySql("DESC sample", CancellationToken.None).SingleAsync();
        await Assert.That(row[NameField]).IsEqualTo("id");
    }
}
