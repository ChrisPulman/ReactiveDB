// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies automatic index layouts for inline constraints.</summary>
public sealed class SqliteAutoInlineTests
{
    /// <summary>Catalog page for the automatic index fixture.</summary>
    private const uint IndexRoot = 3;

    /// <summary>Second automatic index slot.</summary>
    private const int SecondSlot = 2;

    /// <summary>Third automatic index slot.</summary>
    private const int ThirdSlot = 3;

    /// <summary>Fourth automatic index slot.</summary>
    private const int FourthSlot = 4;

    /// <summary>Resolves nullable inline unique columns and text primary keys.</summary>
    /// <param name="column">The column declaration.</param>
    /// <param name="collation">Expected effective collation.</param>
    /// <param name="descending">Expected sort direction.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("value TEXT UNIQUE", "BINARY", false)]
    [Arguments("value TEXT NULL UNIQUE", "BINARY", false)]
    [Arguments("value TEXT UNIQUE COLLATE nocase", "NOCASE", false)]
    [Arguments("value TEXT COLLATE rtrim CONSTRAINT uq UNIQUE ON CONFLICT IGNORE", "RTRIM", false)]
    [Arguments("value TEXT PRIMARY KEY", "BINARY", false)]
    [Arguments("value TEXT PRIMARY KEY ASC COLLATE nocase", "NOCASE", false)]
    [Arguments("value TEXT COLLATE rtrim PRIMARY KEY DESC", "RTRIM", true)]
    [Arguments("value TEXT CONSTRAINT pk PRIMARY KEY DESC COLLATE nocase", "NOCASE", true)]
    public async Task ResolvesInlineConstraint(string column, string collation, bool descending)
    {
        var terms = Resolve($"CREATE TABLE items ({column})", 1);
        await Assert.That(terms.Length).IsEqualTo(1);
        await Assert.That(terms[0]).IsEqualTo((collation, descending));
    }

    /// <summary>Assigns slots in declaration order and retains each column's final collation.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task PreservesInlineDeclarationOrder()
    {
        const string ddl = "CREATE TABLE items (first TEXT UNIQUE COLLATE NOCASE, second TEXT NULL COLLATE RTRIM UNIQUE, third TEXT PRIMARY KEY DESC COLLATE BINARY, fourth INTEGER UNIQUE)";
        await CheckAsync(ddl, 1, "NOCASE", false);
        await CheckAsync(ddl, SecondSlot, "RTRIM", false);
        await CheckAsync(ddl, ThirdSlot, "BINARY", true);
        await CheckAsync(ddl, FourthSlot, "BINARY", false);
    }

    /// <summary>Checks one resolved single-term index.</summary>
    /// <param name="ddl">The table declaration.</param>
    /// <param name="slot">The one-based automatic index slot.</param>
    /// <param name="collation">Expected collation.</param>
    /// <param name="descending">Expected sort direction.</param>
    /// <returns>Verification completion.</returns>
    private static async Task CheckAsync(string ddl, int slot, string collation, bool descending)
    {
        var terms = Resolve(ddl, slot);
        await Assert.That(terms.Length).IsEqualTo(1);
        await Assert.That(terms[0]).IsEqualTo((collation, descending));
    }

    /// <summary>Resolves a catalog entry for an inline automatic index.</summary>
    /// <param name="ddl">The table declaration.</param>
    /// <param name="slot">The one-based automatic index slot.</param>
    /// <returns>The resolved index terms.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static (string Collation, bool Descending)[] Resolve(string ddl, int slot) =>
        SqliteAutoIndex.Resolve(new("index", $"sqlite_autoindex_items_{slot}", "items", IndexRoot, null), ddl);
}
