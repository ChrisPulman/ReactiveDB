// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies effective index collation and physical sort directions.</summary>
public sealed class SqliteSeekLayoutTests
{
    /// <summary>The catalog root page used by the index fixtures.</summary>
    private const uint IndexRootPage = 3;

    /// <summary>The number of terms in the composite fixture.</summary>
    private const int CompositeTermCount = 3;

    /// <summary>The number of terms in the quoted fixture.</summary>
    private const int QuotedTermCount = 2;

    /// <summary>The ordinary table definition shared by index cases.</summary>
    private const string TableSql = "CREATE TABLE items (name TEXT COLLATE NOCASE, code TEXT COLLATE RTRIM, id INTEGER)";

    /// <summary>Resolves inherited and explicit collations for ordinary index terms.</summary>
    /// <param name="sql">Index declaration.</param>
    /// <param name="collation">Expected effective collation.</param>
    /// <param name="descending">Expected descending direction.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments("CREATE INDEX lookup ON items (id)", "BINARY", false)]
    [Arguments("CREATE INDEX lookup ON items (name ASC);", "NOCASE", false)]
    [Arguments("CREATE UNIQUE INDEX IF NOT EXISTS lookup ON items (code DESC)", "RTRIM", true)]
    [Arguments("CREATE INDEX lookup ON items (name COLLATE binary DESC)", "BINARY", true)]
    [Arguments("CREATE INDEX lookup ON items (id COLLATE nocase ASC)", "NOCASE", false)]
    [Arguments("CREATE INDEX lookup ON items (id COLLATE rtrim)", "RTRIM", false)]
    [Arguments("CREATE INDEX lookup ON items (id) WHERE (id > 0 AND (name IS NOT NULL));", "BINARY", false)]
    [Arguments("create index LOOKUP on ITEMS (ID) where id > 0", "BINARY", false)]
    [Arguments("CREATE INDEX lookup ON items (lower(name))", "BINARY", false)]
    [Arguments("CREATE INDEX lookup ON items (upper(name) COLLATE RTRIM DESC)", "RTRIM", true)]
    [Arguments("CREATE INDEX lookup ON items (id + 1)", "BINARY", false)]
    [Arguments("CREATE INDEX lookup ON items (id - 1)", "BINARY", false)]
    [Arguments("CREATE INDEX lookup ON items (id * 2)", "BINARY", false)]
    [Arguments("CREATE INDEX lookup ON items (id / 2)", "BINARY", false)]
    [Arguments("CREATE INDEX lookup ON items (id % 2)", "BINARY", false)]
    [Arguments("CREATE INDEX lookup ON items (name || code)", "BINARY", false)]
    [Arguments("CREATE INDEX lookup ON items (-id)", "BINARY", false)]
    [Arguments("CREATE INDEX lookup ON items (+id)", "BINARY", false)]
    [Arguments("CREATE INDEX lookup ON items (((name)))", "NOCASE", false)]
    [Arguments("CREATE INDEX lookup ON items ((name COLLATE rtrim) DESC)", "RTRIM", true)]
    [Arguments("CREATE INDEX lookup ON items ((((name) COLLATE rtrim)) COLLATE binary)", "BINARY", false)]
    [Arguments("CREATE INDEX lookup ON items (((name COLLATE rtrim) COLLATE binary))", "BINARY", false)]
    [Arguments("CREATE INDEX lookup ON items (((name) || code))", "BINARY", false)]
    [Arguments("CREATE INDEX lookup ON items ((id + 1) * 2 DESC)", "BINARY", true)]
    [Arguments("CREATE INDEX lookup ON items ((id) * 2)", "BINARY", false)]
    [Arguments("CREATE INDEX lookup ON items (((lower(name))) COLLATE nocase)", "NOCASE", false)]
    [Arguments("CREATE INDEX lookup ON items ((+name))", "BINARY", false)]
    [Arguments("CREATE INDEX lookup ON items (((NULL)))", "BINARY", false)]
    [Arguments("CREATE INDEX lookup ON items (42)", "BINARY", false)]
    [Arguments("CREATE INDEX lookup ON items (.25)", "BINARY", false)]
    [Arguments("CREATE INDEX lookup ON items ((3 * id) - 1)", "BINARY", false)]
    public async Task ResolvesIndexTerm(string sql, string collation, bool descending)
    {
        var info = SqliteTableInfo.Parse(TableSql);
        var terms = SqliteSeekLayout.Parse(
            new("index", "lookup", "items", IndexRootPage, sql),
            info);
        await Assert.That(terms.Length).IsEqualTo(1);
        await Assert.That(terms[0].Collation).IsEqualTo(collation);
        await Assert.That(terms[0].Descending).IsEqualTo(descending);
    }

    /// <summary>Preserves term ordering and independent collation overrides.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task ResolvesCompositeTerms()
    {
        var info = SqliteTableInfo.Parse(TableSql);
        var terms = SqliteSeekLayout.Parse(
            new("INDEX", "lookup", "items", IndexRootPage, "CREATE INDEX lookup ON items (code DESC, name COLLATE BINARY ASC, id COLLATE NOCASE)"),
            info);
        await Assert.That(terms.Length).IsEqualTo(CompositeTermCount);
        await Assert.That(terms[0]).IsEqualTo(("RTRIM", true));
        await Assert.That(terms[1]).IsEqualTo(("BINARY", false));
        await Assert.That(terms[2]).IsEqualTo(("NOCASE", false));
    }

    /// <summary>Reads quoted names consistently across table and index definitions.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task ResolvesQuotedIdentifiers()
    {
        var info = SqliteTableInfo.Parse("CREATE TABLE [order items] ([display name] TEXT COLLATE NOCASE, `sort key` INTEGER)");
        var terms = SqliteSeekLayout.Parse(
            new("index", "lookup index", "order items", IndexRootPage, "CREATE INDEX \"lookup index\" ON [order items] (`display name` DESC, [sort key] COLLATE \"RTRIM\" ASC);"),
            info);
        await Assert.That(terms.Length).IsEqualTo(QuotedTermCount);
        await Assert.That(terms[0]).IsEqualTo(("NOCASE", true));
        await Assert.That(terms[1]).IsEqualTo(("RTRIM", false));
    }
}
