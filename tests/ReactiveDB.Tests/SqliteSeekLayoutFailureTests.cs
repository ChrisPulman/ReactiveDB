// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies unsupported seek layouts fail before traversal.</summary>
public sealed class SqliteSeekLayoutFailureTests
{
    /// <summary>Catalog table object type.</summary>
    private const string TableType = "table";

    /// <summary>Index catalog type.</summary>
    private const string IndexType = "index";

    /// <summary>Sample table declaration.</summary>
    private const string SampleSql = "CREATE TABLE sample(value TEXT)";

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
    [Arguments("CREATE INDEX ix ON sample(lower(missing))")]
    [Arguments("CREATE INDEX ix ON sample(value + )")]
    [Arguments("CREATE INDEX ix ON sample(value . other)")]
    [Arguments("CREATE INDEX ix ON sample(value 'alias')")]
    [Arguments("CREATE INDEX ix ON sample(value = 0)")]
    [Arguments("CREATE INDEX ix ON sample(unknown(value))")]
    [Arguments("CREATE INDEX ix ON sample(lower(value) COLLATE unknown)")]
    [Arguments("CREATE INDEX ix ON sample(")]
    [Arguments("CREATE INDEX ix ON sample((value COLLATE))")]
    [Arguments("CREATE INDEX ix ON sample(((value))")]
    [Arguments("CREATE INDEX ix ON sample((value + 2) * )")]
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
        var info = SqliteLogicalRow.Describe(new(TableType, SampleName, SampleName, TableRoot, SampleSql));
        var entry = new SqliteSchemaEntry(IndexType, "ix", SampleName, IndexRoot, sql);
        await Assert.That(() => new SqliteSeekBounds(SqliteSeekLayout.Parse(entry, info), System.Text.Encoding.UTF8, [], [])).Throws<NotSupportedException>();
    }

    /// <summary>Bitwise seek keys evaluate the stored cell using SQLite integer conversion.</summary>
    /// <param name="sql">Index declaration.</param>
    /// <param name="expected">Expected mask result.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("CREATE INDEX ix ON sample(value & 1)", 0L)]
    [Arguments("CREATE INDEX ix ON sample(value | 1)", 7L)]
    public async Task BitwiseKeys(string sql, long expected)
    {
        var info = SqliteLogicalRow.Describe(new(TableType, SampleName, SampleName, TableRoot, SampleSql));
        var entry = new SqliteSchemaEntry(IndexType, "ix", SampleName, IndexRoot, sql);
        var fields = new List<SqliteIndexField>();
        var layout = SqliteSeekLayout.Parse(entry, info, fields);
        _ = new SqliteSeekBounds(layout, System.Text.Encoding.UTF8, [], []);
        await Assert.That(fields.Count).IsEqualTo(1);
        await Assert.That(fields[0].Read(new(1, ["6"]), [])).IsEqualTo(expected);
    }

    /// <summary>Redundant parentheses cannot bypass the expression nesting budget.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ExcessiveGrouping()
    {
        const int depth = SqliteFunctionScope.MaximumNodes;
        var sql = $"CREATE INDEX ix ON sample({new string('(', depth)}value{new string(')', depth)})";
        var info = SqliteTableInfo.Parse(SampleSql);
        var entry = new SqliteSchemaEntry(IndexType, "ix", SampleName, IndexRoot, sql);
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
        var info = SqliteLogicalRow.Describe(new(TableType, SampleName, SampleName, TableRoot, SampleSql));
        var entry = new SqliteSchemaEntry(type, name, SampleName, IndexRoot, sql);
        await Assert.That(() => new SqliteSeekBounds(SqliteSeekLayout.Parse(entry, info), System.Text.Encoding.UTF8, [], [])).Throws<NotSupportedException>();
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
        var entry = new SqliteSchemaEntry(IndexType, "ix", SampleName, IndexRoot, indexSql);
        await Assert.That(() => new SqliteSeekBounds(SqliteSeekLayout.Parse(entry, info), System.Text.Encoding.UTF8, [], [])).Throws<NotSupportedException>();
    }
}
