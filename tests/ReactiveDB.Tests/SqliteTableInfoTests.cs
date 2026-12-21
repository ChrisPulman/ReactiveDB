// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.IO;

namespace ReactiveDB.Tests;

/// <summary>Verifies SQLite table metadata and physical column positions.</summary>
public sealed class SqliteTableInfoTests
{
    /// <summary>Preserves declaration details and ordinary rowid storage order.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task DeclarationDetails()
    {
        const string sql = "CREATE TABLE sample (value TEXT NOT NULL DEFAULT 'hello', id INTEGER PRIMARY KEY, optional BLOB)";
        var table = SqliteTableInfo.Parse(sql);
        await Assert.That(table.Name).IsEqualTo("sample");
        await Assert.That(table.WithoutRowId).IsFalse();
        await Assert.That(table.Strict).IsFalse();
        const int columnCount = 3;
        await Assert.That(table.Columns.Count).IsEqualTo(columnCount);
        var value = table.Columns[0];
        await Assert.That(value.Name).IsEqualTo("value");
        await Assert.That(value.DeclaredType).IsEqualTo("TEXT");
        await Assert.That(value.Ordinal).IsEqualTo(0);
        await Assert.That(value.StorageOrdinal).IsEqualTo(0);
        await Assert.That(value.PrimaryKeyOrdinal).IsEqualTo(0);
        await Assert.That(value.IsNotNull).IsTrue();
        await Assert.That(value.DefaultSql).IsEqualTo("'hello'");
        var key = table.Columns[1];
        await Assert.That(key.PrimaryKeyOrdinal).IsEqualTo(1);
        await Assert.That(key.StorageOrdinal).IsEqualTo(1);
        await Assert.That(key.IsRowIdAlias).IsTrue();
        await Assert.That(key.IsNotNull).IsTrue();
        await Assert.That(table.Columns[2].DefaultSql).IsNull();
        await Assert.That(table.Columns[2].IsNotNull).IsFalse();
    }

    /// <summary>Places composite keys first in key order without changing declaration order.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task WithoutRowIdStorage()
    {
        const string sql = "CREATE TABLE sample (value TEXT, second INTEGER, first TEXT, tail BLOB, PRIMARY KEY(first, second)) WITHOUT ROWID, STRICT";
        var table = SqliteTableInfo.Parse(sql);
        await Assert.That(table.WithoutRowId).IsTrue();
        await Assert.That(table.Strict).IsTrue();
        int[] storage = [2, 1, 0, 3];
        int[] keys = [0, 2, 1, 0];
        for (var index = 0; index < table.Columns.Count; index++)
        {
            var column = table.Columns[index];
            await Assert.That(column.Ordinal).IsEqualTo(index);
            await Assert.That(column.StorageOrdinal).IsEqualTo(storage[index]);
            await Assert.That(column.PrimaryKeyOrdinal).IsEqualTo(keys[index]);
            await Assert.That(column.IsRowIdAlias).IsFalse();
            await Assert.That(column.IsNotNull).IsEqualTo(keys[index] != 0);
        }
    }

    /// <summary>Applies SQLite's exact INTEGER alias and inline DESC exception.</summary>
    /// <param name="declaration">Key declaration.</param>
    /// <param name="alias">Expected alias flag.</param>
    /// <param name="notNull">Expected nullability.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("id INTEGER PRIMARY KEY", true, true)]
    [Arguments("id integer PRIMARY KEY ASC", true, true)]
    [Arguments("id INTEGER PRIMARY KEY DESC", false, false)]
    [Arguments("id INT PRIMARY KEY", false, false)]
    [Arguments("id INTEGER, PRIMARY KEY(id DESC)", true, true)]
    [Arguments("id TEXT PRIMARY KEY", false, false)]
    [Arguments("id TEXT PRIMARY KEY NOT NULL", false, true)]
    [Arguments("id INTEGER", false, false)]
    public async Task RowIdAliases(string declaration, bool alias, bool notNull)
    {
        var column = SqliteTableInfo.Parse($"CREATE TABLE sample ({declaration})").Columns[0];
        await Assert.That(column.IsRowIdAlias).IsEqualTo(alias);
        await Assert.That(column.IsNotNull).IsEqualTo(notNull);
    }

    /// <summary>Strict tables imply non-null primary keys without changing storage order.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task StrictKey()
    {
        const string sql = "CREATE TABLE sample (value ANY, id TEXT, PRIMARY KEY(ID)) STRICT";
        var table = SqliteTableInfo.Parse(sql);
        await Assert.That(table.Strict).IsTrue();
        await Assert.That(table.Columns[1].IsNotNull).IsTrue();
        await Assert.That(table.Columns[1].PrimaryKeyOrdinal).IsEqualTo(1);
        await Assert.That(table.Columns[1].StorageOrdinal).IsEqualTo(1);
        await Assert.That(table.Columns[0].IsNotNull).IsFalse();
    }

    /// <summary>Rejects ambiguous columns and invalid primary key references.</summary>
    /// <param name="sql">Invalid table declaration.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("CREATE TABLE sample (id INTEGER, ID TEXT)")]
    [Arguments("CREATE TABLE sample (a INTEGER PRIMARY KEY, b TEXT PRIMARY KEY)")]
    [Arguments("CREATE TABLE sample (a INTEGER PRIMARY KEY, PRIMARY KEY(a))")]
    [Arguments("CREATE TABLE sample (a INTEGER, PRIMARY KEY(missing))")]
    [Arguments("CREATE TABLE t (id INT, PRIMARY KEY (id, id))")]
    [Arguments("CREATE TABLE sample (a INTEGER, PRIMARY KEY(a, A))")]
    [Arguments("CREATE TABLE sample (a INTEGER) WITHOUT ROWID")]
    public async Task InvalidKeys(string sql) =>
        await Assert.That(() => SqliteTableInfo.Parse(sql)).Throws<InvalidDataException>();
}
