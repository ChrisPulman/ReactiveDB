// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks recognition of safely importable SQLite index definitions.</summary>
public sealed class SqliteImportIndexTests
{
    /// <summary>Catalog type used by explicit indexes.</summary>
    private const string IndexType = "index";

    /// <summary>Catalog index name used by fixture definitions.</summary>
    private const string IndexName = "ix";

    /// <summary>Catalog table name used by fixture definitions.</summary>
    private const string TableName = "items";

    /// <summary>A basic explicit index definition.</summary>
    private const string BasicSql = "CREATE INDEX ix ON items (a)";

    /// <summary>Only an explicit BINARY term overrides an unsupported declared collation.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task InheritedCollation()
    {
        var source = SqliteTableInfo.Parse("CREATE TABLE items (A TEXT COLLATE NOCASE, b INTEGER)");
        var names = SqliteImportIndexes.NonBinaryColumns(source);
        var entry = new SqliteSchemaEntry(IndexType, IndexName, TableName, 1, BasicSql);
        await Assert.That(SqliteImportIndex.TryRead(entry, out _, out _, names)).IsFalse();
        var binary = entry with { Sql = "CREATE INDEX ix ON items (b, a COLLATE BINARY)" };
        await Assert.That(SqliteImportIndex.TryRead(binary, out _, out _, names)).IsTrue();
    }

    /// <summary>Explicit column indexes retain their decoded column order and uniqueness.</summary>
    /// <param name="sql">SQLite CREATE INDEX definition.</param>
    /// <param name="expected">Column names joined in ordinal order.</param>
    /// <param name="expectedUnique">Whether the index is unique.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("CREATE INDEX ix ON items (((a COLLATE NOCASE) COLLATE BINARY), ((b)) DESC)", "a|b", false)]
    [Arguments("CREATE INDEX ix ON items (([NULL]))", "NULL", false)]
    [Arguments(BasicSql, "a", false)]
    [Arguments("create unique index if not exists IX on ITEMS (a desc, b asc);", "a|b", true)]
    [Arguments("CREATE INDEX ix ON items (a COLLATE BINARY, b COLLATE binary DESC, c ASC)", "a|b|c", false)]
    [Arguments("CREATE /* comment */ INDEX \"ix\" ON [items] (\"a\"\"b\" DESC, [c]]d], `e``f` ASC)", "a\"b|c]d|e`f", false)]
    [Arguments("CREATE INDEX 'ix' ON 'items' ('a''b')", "a'b", false)]
    public async Task AcceptsExplicitColumnIndexes(string sql, string expected, bool expectedUnique)
    {
        var entry = new SqliteSchemaEntry(IndexType, IndexName, TableName, 1, sql);
        var accepted = SqliteImportIndex.TryRead(entry, out var columns, out var unique);
        await Assert.That(accepted).IsTrue();
        await Assert.That(string.Join('|', columns)).IsEqualTo(expected);
        await Assert.That(unique).IsEqualTo(expectedUnique);
    }

    /// <summary>Rejects excessive grouping without recursive stack growth.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ExcessiveGrouping()
    {
        const int depth = SqliteFunctionScope.MaximumNodes + 1;
        var sql = $"CREATE INDEX ix ON items ({new string('(', depth)}a{new string(')', depth)})";
        var entry = new SqliteSchemaEntry(IndexType, IndexName, TableName, 1, sql);
        await Assert.That(SqliteImportIndex.TryRead(entry, out _, out _)).IsFalse();
    }

    /// <summary>Catalog names and type are matched independently of case.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CatalogNamesIgnoreCase()
    {
        var entry = new SqliteSchemaEntry("INDEX", "IX", "ITEMS", 1, "CREATE UNIQUE INDEX ix ON items (value)");
        var accepted = SqliteImportIndex.TryRead(entry, out var columns, out var unique);
        await Assert.That(accepted).IsTrue();
        await Assert.That(string.Join('|', columns)).IsEqualTo("value");
        await Assert.That(unique).IsTrue();
    }

    /// <summary>Definitions that cannot preserve semantics do not qualify for import.</summary>
    /// <param name="sql">Unsupported or malformed index definition.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("CREATE INDEX ix ON items ((NULL))")]
    [Arguments("CREATE INDEX ix ON items ((a COLLATE BINARY) COLLATE NOCASE)")]
    [Arguments("CREATE INDEX ix ON items (((a + 1)))")]
    [Arguments("CREATE INDEX ix ON items ((a)")]
    [Arguments("")]
    [Arguments("CREATE INDEX ix ON items ()")]
    [Arguments("CREATE INDEX ix ON items (a,)")]
    [Arguments("CREATE INDEX ix ON items (,a)")]
    [Arguments("CREATE INDEX ix ON items (a b)")]
    [Arguments("CREATE INDEX ix ON items (a, A)")]
    [Arguments("CREATE UNIQUE INDEX ix ON items (a, A)")]
    [Arguments("CREATE INDEX ix ON items (lower(a))")]
    [Arguments("CREATE INDEX ix ON items (a + 1)")]
    [Arguments("CREATE INDEX ix ON items (a COLLATE NOCASE)")]
    [Arguments("CREATE INDEX ix ON items (a COLLATE)")]
    [Arguments("CREATE INDEX ix ON items (a DESC ASC)")]
    [Arguments("CREATE INDEX ix ON items (a) WHERE a > 0")]
    [Arguments("CREATE INDEX ix ON items (a); SELECT 1")]
    [Arguments("CREATE INDEX ix ON items (a);;")]
    [Arguments("CREATE INDEX ix ON items (a")]
    [Arguments("CREATE INDEX ix ON items (\"unterminated)")]
    [Arguments("CREATE INDEX ix ON items (a) /* unterminated")]
    [Arguments("CREATE INDEX ix ON items (a) extra")]
    [Arguments("CREATE INDEX ix ON other (a)")]
    [Arguments("CREATE INDEX other ON items (a)")]
    [Arguments("CREATE INDEX main.ix ON items (a)")]
    [Arguments("CREATE INDEX ix ON main.items (a)")]
    [Arguments("CREATE INDEX")]
    [Arguments("CREATE TABLE ix (a INTEGER)")]
    public async Task RejectsUnsupportedDefinitions(string sql)
    {
        var entry = new SqliteSchemaEntry(IndexType, IndexName, TableName, 1, sql);
        var accepted = SqliteImportIndex.TryRead(entry, out var columns, out var unique);
        await Assert.That(accepted).IsFalse();
        await Assert.That(columns).IsEmpty();
        await Assert.That(unique).IsFalse();
    }

    /// <summary>Missing definitions and catalog entries of another kind are not explicit indexes.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsOtherCatalogEntries()
    {
        var autoIndex = new SqliteSchemaEntry(IndexType, "sqlite_autoindex_items_1", TableName, 1, null);
        var namedAutoIndex = new SqliteSchemaEntry(IndexType, "sqlite_autoindex_items_1", TableName, 1, "CREATE INDEX sqlite_autoindex_items_1 ON items (a)");
        var missingDefinition = new SqliteSchemaEntry(IndexType, IndexName, TableName, 1, null);
        var table = new SqliteSchemaEntry("table", IndexName, TableName, 1, BasicSql);
        await Assert.That(SqliteImportIndex.TryRead(autoIndex, out _, out _)).IsFalse();
        await Assert.That(SqliteImportIndex.TryRead(namedAutoIndex, out _, out _)).IsFalse();
        await Assert.That(SqliteImportIndex.TryRead(missingDefinition, out _, out _)).IsFalse();
        await Assert.That(SqliteImportIndex.TryRead(table, out _, out _)).IsFalse();
    }

    /// <summary>Recognition uses catalog identity and SQL rather than the physical root page.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task PhysicalRootIsNotPartOfParsing()
    {
        var entry = new SqliteSchemaEntry(IndexType, IndexName, TableName, 0, BasicSql);
        var accepted = SqliteImportIndex.TryRead(entry, out var columns, out var unique);
        await Assert.That(accepted).IsTrue();
        await Assert.That(string.Join('|', columns)).IsEqualTo("a");
        await Assert.That(unique).IsFalse();
    }
}
