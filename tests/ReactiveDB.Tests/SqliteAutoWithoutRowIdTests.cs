// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks automatic index slots reserved by WITHOUT ROWID primary keys.</summary>
public sealed class SqliteAutoWithoutRowIdTests
{
    /// <summary>Fixture root page.</summary>
    private const uint RootPage = 3;

    /// <summary>Catalog entry type for indexes.</summary>
    private const string IndexType = "index";

    /// <summary>Table owning the automatic indexes.</summary>
    private const string TableName = "items";

    /// <summary>First automatic index name.</summary>
    private const string FirstIndex = "sqlite_autoindex_items_1";

    /// <summary>Second automatic index name.</summary>
    private const string SecondIndex = "sqlite_autoindex_items_2";

    /// <summary>Third automatic index name.</summary>
    private const string ThirdIndex = "sqlite_autoindex_items_3";

    /// <summary>Case-insensitive built-in collation.</summary>
    private const string NoCase = "NOCASE";

    /// <summary>Trailing-space-insensitive built-in collation.</summary>
    private const string RTrim = "RTRIM";

    /// <summary>Primary key between two distinct unique constraints.</summary>
    private const string CompositeSql = "CREATE TABLE items (a TEXT, b TEXT, c TEXT, UNIQUE(c COLLATE NOCASE DESC), PRIMARY KEY(a DESC, b), UNIQUE(b COLLATE RTRIM)) WITHOUT ROWID";

    /// <summary>Integer primary key declared inline before the unique constraints.</summary>
    private const string InlineIntegerSql = "CREATE TABLE items (id INTEGER PRIMARY KEY, x TEXT COLLATE NOCASE UNIQUE, y TEXT, UNIQUE(y COLLATE RTRIM DESC)) WITHOUT ROWID";

    /// <summary>Integer primary key declared between the unique constraints.</summary>
    private const string TableIntegerSql = "CREATE TABLE items (id INTEGER, x TEXT COLLATE NOCASE UNIQUE, y TEXT, PRIMARY KEY(id), UNIQUE(y COLLATE RTRIM DESC)) WITHOUT ROWID";

    /// <summary>A composite primary key reserves its declaration-order slot.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task CompositePrimaryKeyReservesMiddleSlot()
    {
        var first = SqliteAutoIndex.Resolve(Entry(FirstIndex), CompositeSql);
        await Assert.That(first.Length).IsEqualTo(1);
        await Assert.That(first[0].Collation).IsEqualTo(NoCase);
        await Assert.That(first[0].Descending).IsTrue();
        await Assert.That(static () => SqliteAutoIndex.Resolve(Entry(SecondIndex), CompositeSql)).Throws<NotSupportedException>();
        var third = SqliteAutoIndex.Resolve(Entry(ThirdIndex), CompositeSql);
        await Assert.That(third.Length).IsEqualTo(1);
        await Assert.That(third[0].Collation).IsEqualTo(RTrim);
        await Assert.That(third[0].Descending).IsFalse();
    }

    /// <summary>Text and non-alias integer primary keys reserve their declaration-order slot.</summary>
    /// <param name="sql">Table definition.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments("CREATE TABLE items (id TEXT PRIMARY KEY, x TEXT COLLATE NOCASE UNIQUE) WITHOUT ROWID")]
    [Arguments("CREATE TABLE items (id INT PRIMARY KEY, x TEXT COLLATE NOCASE UNIQUE) WITHOUT ROWID")]
    public async Task NonAliasPrimaryKeyReservesFirstSlot(string sql)
    {
        await Assert.That(() => SqliteAutoIndex.Resolve(Entry(FirstIndex), sql)).Throws<NotSupportedException>();
        var unique = SqliteAutoIndex.Resolve(Entry(SecondIndex), sql);
        await Assert.That(unique.Length).IsEqualTo(1);
        await Assert.That(unique[0].Collation).IsEqualTo(NoCase);
        await Assert.That(unique[0].Descending).IsFalse();
        await Assert.That(() => SqliteAutoIndex.Resolve(Entry(ThirdIndex), sql)).Throws<NotSupportedException>();
    }

    /// <summary>An INTEGER primary key reserves the slot after all unique constraints.</summary>
    /// <param name="sql">Table definition using inline or table-level primary key syntax.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(InlineIntegerSql)]
    [Arguments(TableIntegerSql)]
    public async Task IntegerPrimaryKeyReservesLastSlot(string sql)
    {
        var first = SqliteAutoIndex.Resolve(Entry(FirstIndex), sql);
        await Assert.That(first.Length).IsEqualTo(1);
        await Assert.That(first[0].Collation).IsEqualTo(NoCase);
        await Assert.That(first[0].Descending).IsFalse();
        var second = SqliteAutoIndex.Resolve(Entry(SecondIndex), sql);
        await Assert.That(second.Length).IsEqualTo(1);
        await Assert.That(second[0].Collation).IsEqualTo(RTrim);
        await Assert.That(second[0].Descending).IsTrue();
        await Assert.That(() => SqliteAutoIndex.Resolve(Entry(ThirdIndex), sql)).Throws<NotSupportedException>();
    }

    /// <summary>Creates a schema entry for a requested automatic index.</summary>
    /// <param name="name">Automatic index name.</param>
    /// <returns>The catalog entry.</returns>
    private static SqliteSchemaEntry Entry(string name) => new(IndexType, name, TableName, RootPage, null);
}
