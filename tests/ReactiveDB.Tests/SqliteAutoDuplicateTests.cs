// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks deduplication and ordering of automatic constraint indexes.</summary>
public sealed class SqliteAutoDuplicateTests
{
    /// <summary>SQLite NOCASE token.</summary>
    private const string CaseInsensitive = "NOCASE";

    /// <summary>SQLite RTRIM token.</summary>
    private const string TrimTrailingSpaces = "RTRIM";

    /// <summary>SQLite BINARY token.</summary>
    private const string BinaryOrder = "BINARY";

    /// <summary>First automatic index slot.</summary>
    private const int First = 1;

    /// <summary>Second automatic index slot.</summary>
    private const int Second = 2;

    /// <summary>Third automatic index slot.</summary>
    private const int Third = 3;

    /// <summary>Fourth automatic index slot.</summary>
    private const int Fourth = 4;

    /// <summary>First nonexistent slot.</summary>
    private const int Fifth = 5;

    /// <summary>First unique declaration determines directions when later declarations repeat the same keys and collations.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DeduplicatesCollationsAndKeepsFirstDirections()
    {
        const string ddl = """
            CREATE TABLE records (
                a TEXT COLLATE nocase,
                b TEXT COLLATE rtrim,
                UNIQUE(a DESC, b ASC),
                UNIQUE(a ASC, b DESC),
                UNIQUE(b DESC, a ASC),
                UNIQUE(a COLLATE binary ASC, b DESC),
                UNIQUE(a COLLATE nocase ASC, b COLLATE binary ASC)
            )
            """;
        await CheckAsync(ddl, First, [(CaseInsensitive, true), (TrimTrailingSpaces, false)]);
        await CheckAsync(ddl, Second, [(TrimTrailingSpaces, true), (CaseInsensitive, false)]);
        await CheckAsync(ddl, Third, [(BinaryOrder, false), (TrimTrailingSpaces, true)]);
        await CheckAsync(ddl, Fourth, [(CaseInsensitive, false), (BinaryOrder, false)]);
        await Assert.That(static () => SqliteAutoIndex.Resolve(Entry(Fifth), ddl)).Throws<NotSupportedException>();
    }

    /// <summary>Inline and table constraints deduplicate default BINARY but preserve distinct collations and column orders.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task InlineAndTableKeysShareSlotsOnlyWhenEquivalent()
    {
        const string ddl = """
            CREATE TABLE records (
                a TEXT UNIQUE,
                b TEXT,
                UNIQUE(a COLLATE binary DESC),
                UNIQUE(a COLLATE nocase ASC),
                UNIQUE(a COLLATE nocase DESC),
                UNIQUE(a, b),
                UNIQUE(b, a)
            )
            """;
        await CheckAsync(ddl, First, [(BinaryOrder, false)]);
        await CheckAsync(ddl, Second, [(CaseInsensitive, false)]);
        await CheckAsync(ddl, Third, [(BinaryOrder, false), (BinaryOrder, false)]);
        await CheckAsync(ddl, Fourth, [(BinaryOrder, false), (BinaryOrder, false)]);
        await Assert.That(static () => SqliteAutoIndex.Resolve(Entry(Fifth), ddl)).Throws<NotSupportedException>();
    }

    /// <summary>Compares the resolved key collations and directions in order.</summary>
    /// <param name="ddl">Owning table definition.</param>
    /// <param name="slot">One-based automatic index slot.</param>
    /// <param name="expected">Expected ordered key information.</param>
    /// <returns>Test completion.</returns>
    private static async Task CheckAsync(string ddl, int slot, (string Collation, bool Descending)[] expected)
    {
        var actual = SqliteAutoIndex.Resolve(Entry(slot), ddl);
        await Assert.That(actual).IsEquivalentTo(expected, TUnit.Assertions.Enums.CollectionOrdering.Matching);
    }

    /// <summary>Creates an automatic-index schema entry for the fixture table.</summary>
    /// <param name="slot">One-based automatic index slot.</param>
    /// <returns>Schema entry.</returns>
    private static SqliteSchemaEntry Entry(int slot) => new("index", $"sqlite_autoindex_records_{slot}", "records", Third, null);
}
