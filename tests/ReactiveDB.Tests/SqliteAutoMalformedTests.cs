// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks automatic-index resolution rejects malformed table key declarations.</summary>
public sealed class SqliteAutoMalformedTests
{
    /// <summary>The first automatic constraint index on the fixture table.</summary>
    private static readonly SqliteSchemaEntry Entry = new("index", "sqlite_autoindex_t_1", "t", 3, null);

    /// <summary>Malformed suffixes, missing terms and expressions cannot be interpreted as simple indexed columns.</summary>
    /// <param name="constraint">Invalid table constraint.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("UNIQUE(a) unexpected")]
    [Arguments("UNIQUE(a) ON CONFLICT")]
    [Arguments("UNIQUE(a) ON CONFLICT unknown")]
    [Arguments("UNIQUE")]
    [Arguments("UNIQUE()")]
    [Arguments("UNIQUE(a,)")]
    [Arguments("UNIQUE(,a)")]
    [Arguments("UNIQUE(lower(a))")]
    [Arguments("UNIQUE(a+1)")]
    [Arguments("UNIQUE(a COLLATE)")]
    [Arguments("UNIQUE(a SIDEWAYS)")]
    [Arguments("CONSTRAINT named UNIQUE()")]
    public async Task RejectsMalformedUniqueConstraint(string constraint)
    {
        var sql = $"CREATE TABLE t(a TEXT,{constraint})";
        await Assert.That(() => SqliteAutoIndex.Resolve(Entry, sql)).Throws<InvalidDataException>();
    }

    /// <summary>An automatic index cannot be resolved from a UNIQUE key referring to an undeclared table column.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsUnknownUniqueColumn()
    {
        const string sql = "CREATE TABLE t(a TEXT,UNIQUE(missing))";
        await Assert.That(static () => SqliteAutoIndex.Resolve(Entry, sql)).Throws<InvalidDataException>();
    }

    /// <summary>Missing or unrelated table definitions cannot supply the index order.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsMissingOrDifferentOwner()
    {
        await Assert.That(static () => SqliteAutoIndex.Resolve(Entry, null)).Throws<InvalidDataException>();
        await Assert.That(static () => SqliteAutoIndex.Resolve(Entry, "CREATE TABLE other(a TEXT UNIQUE)")).Throws<NotSupportedException>();
    }

    /// <summary>Unknown table constraints cannot silently shift the index order.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsUnknownConstraint()
    {
        var collector = new SqliteAutoIndex();
        await Assert.That(() => collector.Table(["CONSTRAINT", "named", "UNKNOWN"])).Throws<InvalidDataException>();
    }

    /// <summary>A unique constraint sharing the storage key has no separate index root.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsSharedStorageSlot()
    {
        const string sql = "CREATE TABLE t(a TEXT UNIQUE, PRIMARY KEY(a)) WITHOUT ROWID";
        await Assert.That(static () => SqliteAutoIndex.Resolve(Entry, sql)).Throws<NotSupportedException>();
    }
}
