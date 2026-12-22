// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies unsupported seek layouts fail before traversal.</summary>
public sealed class SqliteSeekLayoutFailureTests
{
    /// <summary>Catalog table object type.</summary>
    private const string TableType = "table";

    /// <summary>Fixture table name.</summary>
    private const string SampleName = "sample";

    /// <summary>Fixture table root page.</summary>
    private const uint TableRoot = 2;

    /// <summary>Fixture index root page.</summary>
    private const uint IndexRoot = 3;

    /// <summary>Rejects malformed declarations and unsupported index terms.</summary>
    /// <param name="sql">Unsupported index declaration.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("")]
    [Arguments("DROP INDEX ix")]
    [Arguments("CREATE INDEX IF EXISTS ix ON sample(value)")]
    [Arguments("CREATE INDEX IF NOT ix ON sample(value)")]
    [Arguments("CREATE INDEX other ON sample(value)")]
    [Arguments("CREATE INDEX ix ON other(value)")]
    [Arguments("CREATE INDEX ix ON sample(missing)")]
    [Arguments("CREATE INDEX ix ON sample(value COLLATE custom)")]
    [Arguments("CREATE INDEX ix ON sample(lower(value))")]
    [Arguments("CREATE INDEX ix ON sample(value + 1)")]
    [Arguments("CREATE INDEX ix ON sample()")]
    [Arguments("CREATE INDEX ix ON sample(value,)")]
    [Arguments("CREATE INDEX ix ON sample(value")]
    [Arguments("CREATE INDEX ix ON sample(value) WHERE")]
    [Arguments("CREATE INDEX ix ON sample(value) WHERE ;")]
    [Arguments("CREATE INDEX ix ON sample(value) WHERE (value IS NULL")]
    [Arguments("CREATE INDEX ix ON sample(value) WHERE value IS NULL)")]
    [Arguments("CREATE INDEX ix ON sample(value) garbage")]
    [Arguments("CREATE INDEX ix ON sample(value); SELECT 1")]
    [Arguments("CREATE INDEX ix ON sample(value);;")]
    [Arguments("CREATE INDEX ix ON sample(value) WHERE value = 'unterminated")]
    public async Task UnsupportedDeclarations(string sql)
    {
        const string tableSql = "CREATE TABLE sample(value TEXT)";
        var info = SqliteLogicalRow.Describe(new(TableType, SampleName, SampleName, TableRoot, tableSql));
        var entry = new SqliteSchemaEntry("index", "ix", SampleName, IndexRoot, sql);
        await Assert.That(() => SqliteSeekLayout.Parse(entry, info)).Throws<NotSupportedException>();
    }

    /// <summary>Rejects catalog entries without an explicit usable index definition.</summary>
    /// <param name="type">Catalog object type.</param>
    /// <param name="name">Catalog object name.</param>
    /// <param name="sql">Optional definition.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments(TableType, "ix", "CREATE INDEX ix ON sample(value)")]
    [Arguments("index", "ix", null)]
    [Arguments("index", "sqlite_autoindex_sample_1", "CREATE INDEX sqlite_autoindex_sample_1 ON sample(value)")]
    public async Task UnsupportedCatalogEntries(string type, string name, string? sql)
    {
        const string tableSql = "CREATE TABLE sample(value TEXT)";
        var info = SqliteLogicalRow.Describe(new(TableType, SampleName, SampleName, TableRoot, tableSql));
        var entry = new SqliteSchemaEntry(type, name, SampleName, IndexRoot, sql);
        await Assert.That(() => SqliteSeekLayout.Parse(entry, info)).Throws<NotSupportedException>();
    }

    /// <summary>Rejects inherited custom collations and mismatched owning metadata.</summary>
    /// <param name="tableSql">Owning table declaration.</param>
    /// <param name="tableName">Owning metadata name.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("CREATE TABLE sample(value TEXT COLLATE custom)", SampleName)]
    [Arguments("CREATE TABLE other(value TEXT)", "other")]
    public async Task UnsupportedOwningMetadata(string tableSql, string tableName)
    {
        const string indexSql = "CREATE INDEX ix ON sample(value)";
        var info = SqliteLogicalRow.Describe(new(TableType, tableName, tableName, TableRoot, tableSql));
        var entry = new SqliteSchemaEntry("index", "ix", SampleName, IndexRoot, indexSql);
        await Assert.That(() => SqliteSeekLayout.Parse(entry, info)).Throws<NotSupportedException>();
    }
}
