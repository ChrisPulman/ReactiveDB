// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks automatic-index catalog identities cannot select an unrelated or nonexistent constraint.</summary>
public sealed class SqliteAutoCatalogTests
{
    /// <summary>Catalog object type.</summary>
    private const string IndexType = "index";

    /// <summary>Owning table name.</summary>
    private const string Table = "items";

    /// <summary>Valid first automatic index name.</summary>
    private const string FirstIndex = "sqlite_autoindex_items_1";

    /// <summary>Harmless nonzero root page for catalog fixtures.</summary>
    private const uint RootPage = 3;

    /// <summary>Two allocated constraint indexes.</summary>
    private const string Definition = "CREATE TABLE items(a TEXT UNIQUE,b INTEGER UNIQUE)";

    /// <summary>Rejects malformed automatic names and unallocated ordinals without treating them as explicit index SQL.</summary>
    /// <param name="name">Untrusted index name.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("")]
    [Arguments(" ")]
    [Arguments("named_index")]
    [Arguments("sqlite_autoindex_items_")]
    [Arguments("sqlite_autoindex_items_0")]
    [Arguments("sqlite_autoindex_items_-1")]
    [Arguments("sqlite_autoindex_items_01")]
    [Arguments("sqlite_autoindex_items_+1")]
    [Arguments("sqlite_autoindex_items_1 ")]
    [Arguments("sqlite_autoindex_items_1suffix")]
    [Arguments("sqlite_autoindex_items_3")]
    [Arguments("sqlite_autoindex_items_2147483648")]
    [Arguments("sqlite_autoindex_items_999999999999999999999999")]
    [Arguments("sqlite_autoindex_other_1")]
    [Arguments("sqlite_autoindex_items_1\0suffix")]
    public async Task InvalidNamesAndMissingSlotsAreUnsupported(string name)
    {
        var entry = new SqliteSchemaEntry(IndexType, name, Table, RootPage, null);
        await Assert.That(() => SqliteAutoIndex.Resolve(entry, Definition)).Throws<NotSupportedException>();
    }

    /// <summary>Rejects owner, object type and explicit-SQL spoofing in otherwise plausible catalog entries.</summary>
    /// <param name="type">Catalog object type.</param>
    /// <param name="owner">Catalog owner.</param>
    /// <param name="sql">Unexpected stored SQL.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("table", Table, null)]
    [Arguments("view", Table, null)]
    [Arguments(IndexType, "other", null)]
    [Arguments(IndexType, Table, "")]
    [Arguments(IndexType, Table, "CREATE INDEX sqlite_autoindex_items_1 ON items(a)")]
    public async Task CatalogSpoofingIsUnsupported(string type, string owner, string? sql)
    {
        var entry = new SqliteSchemaEntry(type, FirstIndex, owner, RootPage, sql);
        await Assert.That(() => SqliteAutoIndex.Resolve(entry, Definition)).Throws<NotSupportedException>();
    }

    /// <summary>A WITHOUT ROWID primary-key slot remains reserved while missing subsequent slots remain unsupported.</summary>
    /// <param name="name">Reserved or missing index name.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(FirstIndex)]
    [Arguments("sqlite_autoindex_items_2")]
    public async Task ReservedAndMissingOrdinalsCannotBeSought(string name)
    {
        var entry = new SqliteSchemaEntry(IndexType, name, Table, RootPage, null);
        const string sql = "CREATE TABLE items(a TEXT PRIMARY KEY) WITHOUT ROWID";
        await Assert.That(() => SqliteAutoIndex.Resolve(entry, sql)).Throws<NotSupportedException>();
    }
}
