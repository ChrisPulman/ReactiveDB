// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB.Tests;

/// <summary>Checks automatic-index slot numbering for row identifier aliases.</summary>
public sealed class SqliteAutoRowIdTests
{
    /// <summary>SQLite NOCASE token.</summary>
    private const string CaseInsensitive = "NOCASE";

    /// <summary>Second automatic-index slot.</summary>
    private const int Second = 2;

    /// <summary>Third automatic-index slot.</summary>
    private const int Third = 3;

    /// <summary>Automatic-index root page used by the fixture.</summary>
    private const uint RootPage = 3;

    /// <summary>Row identifier aliases consume no automatic-index slot before another unique key.</summary>
    /// <param name="sql">Table declaration with an alias and a unique text column.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("CREATE TABLE items (id INTEGER PRIMARY KEY, code TEXT COLLATE NOCASE UNIQUE)")]
    [Arguments("CREATE TABLE items (id [INTEGER] PRIMARY KEY, code TEXT COLLATE NOCASE UNIQUE)")]
    [Arguments("CREATE TABLE items (id \"INTEGER\" PRIMARY KEY, code TEXT COLLATE NOCASE UNIQUE)")]
    [Arguments("CREATE TABLE items (id 'INTEGER' PRIMARY KEY, code TEXT COLLATE NOCASE UNIQUE)")]
    [Arguments("CREATE TABLE items (id `INTEGER` PRIMARY KEY, code TEXT COLLATE NOCASE UNIQUE)")]
    [Arguments("CREATE TABLE items (id integer PRIMARY KEY ASC, code TEXT COLLATE NOCASE UNIQUE)")]
    [Arguments("CREATE TABLE items (id INTEGER PRIMARY KEY AUTOINCREMENT, code TEXT COLLATE NOCASE UNIQUE)")]
    [Arguments("CREATE TABLE items (code TEXT COLLATE NOCASE UNIQUE, id INTEGER, PRIMARY KEY(id))")]
    [Arguments("CREATE TABLE items (code TEXT COLLATE NOCASE UNIQUE, id INTEGER, PRIMARY KEY(id DESC))")]
    public async Task AliasDoesNotConsumeSlot(string sql)
    {
        await CheckAsync(sql, 1, CaseInsensitive, false);
        await Assert.That(() => Resolve(sql, Second)).Throws<NotSupportedException>();
    }

    /// <summary>Only an inline descending INTEGER primary key uses an index slot.</summary>
    /// <param name="declaration">Inline primary-key declaration.</param>
    /// <param name="collation">Expected primary-key collation.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("id INTEGER PRIMARY KEY DESC", "BINARY")]
    [Arguments("id INTEGER COLLATE RTRIM CONSTRAINT pk PRIMARY KEY DESC", "RTRIM")]
    public async Task InlineDescendingConsumesSlot(string declaration, string collation)
    {
        var sql = $"CREATE TABLE items ({declaration}, code TEXT COLLATE NOCASE UNIQUE)";
        await CheckAsync(sql, 1, collation, true);
        await CheckAsync(sql, Second, CaseInsensitive, false);
        await Assert.That(() => Resolve(sql, Third)).Throws<NotSupportedException>();
    }

    /// <summary>Similar but nonexact integer type names do not create row identifier aliases.</summary>
    /// <param name="declaration">Nonalias primary-key declaration.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("id INT PRIMARY KEY")]
    [Arguments("id BIGINT PRIMARY KEY")]
    public async Task OtherIntegerTypeConsumesSlot(string declaration)
    {
        var sql = $"CREATE TABLE items ({declaration}, code TEXT COLLATE NOCASE UNIQUE)";
        await CheckAsync(sql, 1, "BINARY", false);
        await CheckAsync(sql, Second, CaseInsensitive, false);
    }

    /// <summary>A WITHOUT ROWID primary key reserves a slot but cannot itself be sought.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task WithoutRowIdReservesPrimaryKeySlot()
    {
        const string sql = "CREATE TABLE items (id INTEGER PRIMARY KEY, code TEXT COLLATE NOCASE UNIQUE) WITHOUT ROWID";
        await CheckAsync(sql, 1, CaseInsensitive, false);
        await Assert.That(static () => Resolve(sql, Second)).Throws<NotSupportedException>();
    }

    /// <summary>Checks one resolved single-column key.</summary>
    /// <param name="sql">Table declaration.</param>
    /// <param name="slot">Automatic-index slot.</param>
    /// <param name="collation">Expected collation.</param>
    /// <param name="descending">Expected direction.</param>
    /// <returns>Assertion completion.</returns>
    private static async Task CheckAsync(string sql, int slot, string collation, bool descending)
    {
        var terms = Resolve(sql, slot);
        await Assert.That(terms.Length).IsEqualTo(1);
        await Assert.That(terms[0].Collation).IsEqualTo(collation);
        await Assert.That(terms[0].Descending).IsEqualTo(descending);
    }

    /// <summary>Resolves a synthetic automatic index for the table.</summary>
    /// <param name="sql">Table declaration.</param>
    /// <param name="slot">One-based automatic-index slot.</param>
    /// <returns>Resolved collation and direction terms.</returns>
    private static (string Collation, bool Descending)[] Resolve(string sql, int slot)
    {
        var name = string.Create(CultureInfo.InvariantCulture, $"sqlite_autoindex_items_{slot}");
        var entry = new SqliteSchemaEntry("index", name, "items", RootPage, null);
        return SqliteAutoIndex.Resolve(entry, sql);
    }
}
