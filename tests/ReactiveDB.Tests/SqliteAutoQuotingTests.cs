// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks automatic constraint index parsing preserves literal quoted identifiers and exact owner suffixes.</summary>
public sealed class SqliteAutoQuotingTests
{
    /// <summary>SQLite index token.</summary>
    private const string CatalogIndex = "index";

    /// <summary>Snapshot root page used by the synthetic catalog entry.</summary>
    private const uint RootPage = 3;

    /// <summary>Table names with punctuation and underscores are matched literally before parsing the slot suffix.</summary>
    /// <param name="table">Exact owning table name.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("table_with_underscores_2_")]
    [Arguments("table,with(parentheses)")]
    [Arguments("table\"quoted")]
    public async Task ExactQuotedOwnerNamesResolveAsync(string table)
    {
        var quoted = table.Replace("\"", "\"\"", StringComparison.Ordinal);
        var sql = $"CREATE TABLE \"{quoted}\" (\"value,one\" TEXT COLLATE NOCASE UNIQUE)";
        var entry = new SqliteSchemaEntry(CatalogIndex, $"sqlite_autoindex_{table}_1", table, RootPage, null);
        var terms = SqliteAutoIndex.Resolve(entry, sql);
        await Assert.That(terms.Length).IsEqualTo(1);
        await Assert.That(terms[0].Collation).IsEqualTo("NOCASE");
        await Assert.That(terms[0].Descending).IsFalse();
    }

    /// <summary>Quoted commas, parentheses and escaped double quotes remain column names within table constraints.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task PunctuationInsideQuotedTermsDoesNotSplitConstraintAsync()
    {
        const string table = "t_2__";
        const string sql = "CREATE TABLE \"t_2__\" (\"a,b\" TEXT, \"c)\"\"d\" TEXT,"
            + " CONSTRAINT \"constraint,(name)\" UNIQUE (\"a,b\" COLLATE NOCASE DESC, \"c)\"\"d\" COLLATE RTRIM ASC))";
        var entry = new SqliteSchemaEntry(CatalogIndex, $"sqlite_autoindex_{table}_1", table, RootPage, null);
        var terms = SqliteAutoIndex.Resolve(entry, sql);
        const int count = 2;
        await Assert.That(terms.Length).IsEqualTo(count);
        await Assert.That(terms[0].Collation).IsEqualTo("NOCASE");
        await Assert.That(terms[0].Descending).IsTrue();
        await Assert.That(terms[1].Collation).IsEqualTo("RTRIM");
        await Assert.That(terms[1].Descending).IsFalse();
    }

    /// <summary>Suffix-shaped text in an owner cannot be confused with a different owner or an extra suffix.</summary>
    /// <param name="indexName">Incorrect automatic index identity.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("sqlite_autoindex_t_1")]
    [Arguments("sqlite_autoindex_t_2___1_extra")]
    [Arguments("sqlite_autoindex_t_2___0")]
    public async Task IncorrectOwnerOrSuffixIsRejectedAsync(string indexName)
    {
        var entry = new SqliteSchemaEntry(CatalogIndex, indexName, "t_2__", RootPage, null);
        const string sql = "CREATE TABLE \"t_2__\" (\"value\" TEXT UNIQUE)";
        await Assert.That(() => SqliteAutoIndex.Resolve(entry, sql)).Throws<NotSupportedException>();
    }
}
