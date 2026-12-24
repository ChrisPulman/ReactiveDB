// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks that UNIQUE tokens outside key constraints do not allocate automatic indexes.</summary>
public sealed class SqliteAutoNoiseTests
{
    /// <summary>Rejects nonexistent slots for table definitions containing only non-key UNIQUE text.</summary>
    /// <param name="ddl">Table declaration.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("CREATE TABLE t (v TEXT DEFAULT 'UNIQUE')")]
    [Arguments("CREATE TABLE t (v TEXT CHECK(v <> 'UNIQUE'))")]
    [Arguments("CREATE TABLE t (v TEXT CONSTRAINT \"UNIQUE\" CHECK(v <> 'x'))")]
    [Arguments("CREATE TABLE t (v TEXT, CONSTRAINT \"UNIQUE\" CHECK(v <> 'x'))")]
    [Arguments("CREATE TABLE t (v TEXT REFERENCES parent(\"UNIQUE\"))")]
    [Arguments("CREATE TABLE t (v TEXT, FOREIGN KEY(v) REFERENCES parent(\"UNIQUE\"))")]
    [Arguments("CREATE TABLE t (v TEXT, generated TEXT GENERATED ALWAYS AS ('UNIQUE') VIRTUAL)")]
    [Arguments("CREATE TABLE t (\"UNIQUE\" TEXT)")]
    public async Task NonKeyTokensDoNotCreateSlots(string ddl)
    {
        const uint root = 3;
        var entry = new SqliteSchemaEntry("index", "sqlite_autoindex_t_1", "t", root, null);
        await Assert.That(() => SqliteAutoIndex.Resolve(entry, ddl)).Throws<NotSupportedException>();
    }

    /// <summary>Numbers a genuine UNIQUE constraint after unrelated expressions and named constraints.</summary>
    /// <param name="noise">Non-key column or table constraint.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("v TEXT DEFAULT 'UNIQUE'")]
    [Arguments("v TEXT CHECK(v <> 'UNIQUE')")]
    [Arguments("v TEXT CONSTRAINT \"UNIQUE\" CHECK(v <> 'x')")]
    [Arguments("v TEXT REFERENCES parent(\"UNIQUE\")")]
    [Arguments("v TEXT, generated TEXT AS ('UNIQUE') STORED")]
    public async Task GenuineKeyKeepsFirstSlot(string noise)
    {
        const uint root = 3;
        var ddl = $"CREATE TABLE t ({noise}, actual TEXT COLLATE NOCASE UNIQUE)";
        var entry = new SqliteSchemaEntry("index", "sqlite_autoindex_t_1", "t", root, null);
        var terms = SqliteAutoIndex.Resolve(entry, ddl);
        await Assert.That(terms.Length).IsEqualTo(1);
        await Assert.That(terms[0].Collation).IsEqualTo("NOCASE");
        await Assert.That(terms[0].Descending).IsFalse();
        var missing = entry with { Name = "sqlite_autoindex_t_2" };
        await Assert.That(() => SqliteAutoIndex.Resolve(missing, ddl)).Throws<NotSupportedException>();
    }
}
