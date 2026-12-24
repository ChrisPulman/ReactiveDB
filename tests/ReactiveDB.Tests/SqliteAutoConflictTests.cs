// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks automatic-index declaration order across conflict policies and table modifiers.</summary>
public sealed class SqliteAutoConflictTests
{
    /// <summary>Default collation.</summary>
    private const string BinaryCollation = "BINARY";

    /// <summary>Case-insensitive collation.</summary>
    private const string NoCaseCollation = "NOCASE";

    /// <summary>Schema root page used only for binding.</summary>
    private const uint RootPage = 3;

    /// <summary>UNIQUE declarations surrounding a distinct-column primary key keep their slots for every conflict action.</summary>
    /// <param name="policy">Conflict action.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("ROLLBACK")]
    [Arguments("ABORT")]
    [Arguments("FAIL")]
    [Arguments("IGNORE")]
    [Arguments("REPLACE")]
    public async Task InlineConflictActionsPreserveIndexSlots(string policy)
    {
        var sql = $"CREATE TABLE t (a TEXT COLLATE NOCASE UNIQUE ON CONFLICT {policy}, "
            + $"b TEXT COLLATE RTRIM PRIMARY KEY DESC ON CONFLICT {policy}, c TEXT UNIQUE ON CONFLICT {policy})";
        await Check(sql, "sqlite_autoindex_t_1", NoCaseCollation, false);
        await Check(sql, "sqlite_autoindex_t_2", "RTRIM", true);
        await Check(sql, "sqlite_autoindex_t_3", BinaryCollation, false);
    }

    /// <summary>Temporary and strict IF NOT EXISTS table headers do not alter automatic constraint numbering.</summary>
    /// <param name="header">Table creation prefix.</param>
    /// <param name="suffix">Table mode suffix.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("CREATE TABLE IF NOT EXISTS", " STRICT")]
    [Arguments("CREATE TEMP TABLE IF NOT EXISTS", "")]
    [Arguments("CREATE TEMPORARY TABLE IF NOT EXISTS", " STRICT")]
    public async Task TableModifiersPreserveConflictConstraints(string header, string suffix)
    {
        var sql = $"{header} t (a TEXT UNIQUE ON CONFLICT IGNORE, b TEXT PRIMARY KEY ON CONFLICT REPLACE, "
            + $"c TEXT COLLATE NOCASE UNIQUE ON CONFLICT FAIL){suffix}";
        await Check(sql, "sqlite_autoindex_t_1", BinaryCollation, false);
        await Check(sql, "sqlite_autoindex_t_2", BinaryCollation, false);
        await Check(sql, "sqlite_autoindex_t_3", NoCaseCollation, false);
    }

    /// <summary>Checks one automatically allocated index binding.</summary>
    /// <param name="sql">Table DDL.</param>
    /// <param name="name">Requested automatic index name.</param>
    /// <param name="collation">Expected normalized collation.</param>
    /// <param name="descending">Expected key direction.</param>
    /// <returns>Verification completion.</returns>
    private static async Task Check(string sql, string name, string collation, bool descending)
    {
        var entry = new SqliteSchemaEntry("index", name, "t", RootPage, null);
        var terms = SqliteAutoIndex.Resolve(entry, sql);
        await Assert.That(terms.Length).IsEqualTo(1);
        await Assert.That(terms[0].Collation).IsEqualTo(collation);
        await Assert.That(terms[0].Descending).IsEqualTo(descending);
    }
}
